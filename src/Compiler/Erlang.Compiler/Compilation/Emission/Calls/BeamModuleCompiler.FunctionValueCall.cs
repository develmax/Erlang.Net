using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private static bool HasFunctionValueCall(Expr expression) =>
        expression is Expr.Apply
        || expression is not Expr.Fun { SelfName: not null }
            && LocalFunctionEntries.Children(expression).Any(HasFunctionValueCall);

    private readonly HashSet<Expr.Apply> provenCallbackSites = new(ReferenceEqualityComparer.Instance);

    private readonly HashSet<Expr.Apply> functionOnlyCallbackSites = new(ReferenceEqualityComparer.Instance);

    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDirectFunctionValueCall(FunctionDefinition function)
        {
            if (function.Clauses is not [{ Guard: null, Body: Expr.Apply { Function: Expr.Variable target } apply } clause]
                || !HasUnconditionalParameters(clause))
            {
                return false;
            }

            var registers = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int index = 0; index < clause.Patterns.Count; index++)
            {
                if (clause.Patterns[index] is Pattern.Variable { Name: not VariableScopeNames.Wildcard } parameter)
                {
                    registers.Add(parameter.Name, index);
                }
            }

            if (!registers.TryGetValue(target.Name, out int targetRegister))
            {
                return false;
            }

            var moves = new List<(int Destination, int Source)>();
            var constants = new List<(int Destination, Term Value)>();
            int live = targetRegister + 1;
            for (int index = 0; index < apply.Arguments.Count; index++)
            {
                Expr argument = apply.Arguments[index];
                if (argument is Expr.Variable variable && registers.TryGetValue(variable.Name, out int source))
                {
                    live = Math.Max(live, source + 1);
                    if (source != index)
                    {
                        moves.Add((index, source));
                    }
                }
                else if (AttributeLiteral.TryNormalizeConstant(argument, out Term value))
                {
                    constants.Add((index, value));
                }
                else
                {
                    return false;
                }
            }

            int arity = apply.Arguments.Count;
            if (targetRegister != arity)
            {
                moves.Add((arity, targetRegister));
            }

            EmitFrameAllocation(live, 0);
            owner.EmitArgumentMoves(moves, constants);
            EmitFunctionValueCallOpcode(apply);
            owner.EmitFrameReturn(0);

            return true;
        }

        private void EmitFunctionValueCall(Expr.Apply apply)
        {
            if (IsClosureSelfCall(apply))
            {
                EmitClosureSelfCall(apply, tail: false);

                return;
            }

            int operandBase = nextSlot;
            int target = ValueSlot(apply.Function, null);
            LoadCallArguments(apply.Arguments, null);
            Load(target, apply.Arguments.Count);
            EmitFunctionValueCallOpcode(apply);
            ReleaseOperandSlots(operandBase);
        }

        // Join only proven local inputs. Unknown callers and shadowing
        // prevent both an arity proof and a static target.
        private HashSet<Expr.Fun>? KnownCallbackTargets(Expr.Apply apply)
        {
            if ((recursiveClosure?.General ?? parentFunction) is not { } parent
                || recursiveClosure is { SelfName: not null } or { General: null }
                || apply.Function is not Expr.Variable parameter || !CanUseEntryTypeFacts())
            {
                return null;
            }

            var targets = new HashSet<Expr.Fun>(ReferenceEqualityComparer.Instance);
            foreach (var clause in parent.Clauses)
            {
                int input = FindAtomParameter(clause.Patterns, parameter.Name);
                if (input < 0 || !LocalFunctionEntries.Walk(clause.Body).Any(node => ReferenceEquals(node, apply)))
                {
                    continue;
                }

                if (LocalFunctionEntries.Walk(clause.Body).Any(node =>
                    node is Expr.Fun or Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension
                    && LocalFunctionEntries.Walk(node).Any(nested => ReferenceEquals(nested, apply))))
                {
                    return null;
                }

                // Lifted parameters follow explicit arguments. Resolve only
                // a free name bound before creation in this lexical clause.
                var lifted = recursiveClosure;
                if (lifted is { SourceLambda: { SelfName: null } lambda, LexicalOwner: { } outer }
                    && input >= parent.Arity - lifted.CaptureCount)
                {
                    foreach (var row in outer.Clauses)
                    {
                        if (!LocalFunctionEntries.Walk(row.Body).Any(node => ReferenceEquals(node, lambda))
                            || LocalFunctionEntries.Walk(row.Body).Any(node => !ReferenceEquals(node, lambda)
                                && node is Expr.Fun or Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension
                                && LocalFunctionEntries.Walk(node).Any(child => ReferenceEquals(child, lambda))))
                        {
                            continue;
                        }

                        if (row.Body is Expr.Sequence sequence && sequence.Items
                            .TakeWhile(item => !LocalFunctionEntries.Walk(item).Any(node => ReferenceEquals(node, lambda)))
                            .Any(item => item is Expr.Match { Pattern: Pattern.Variable bound, Value: var source }
                                && bound.Name == parameter.Name && Accept(source)))
                        {
                            return targets;
                        }

                        int captured = FindAtomParameter(row.Patterns, parameter.Name);

                        return captured >= 0 && Closed(outer, captured) ? targets : null;
                    }
                }

                return lifted is null && Closed(parent, input) ? targets : null;
            }

            return null;

            bool Closed(FunctionDefinition function, int argument) =>
                HasClosedRelayedInputs(function, argument, (caller, site, column) =>
                    HasKnownArgumentBinding(
                        caller,
                        site,
                        column,
                        Accept
                    ));

            bool Accept(Expr expression)
            {
                if (expression is not Expr.Fun { Clauses.Count: > 0 } literal)
                {
                    return false;
                }

                targets.Add(literal);

                return true;
            }
        }

        private void EmitFunctionValueCallOpcode(Expr.Apply apply)
        {
            var previous = location;
            owner.EmitArithmeticLine(apply.SourceLine, ref previous);
            // beam_ssa_type:opt_fun_call and beam_ssa_codegen:fun_call_tag.
            // A known closure with an environment needs the actual lambda
            // table entry. A join of different callees can prove just arity.
            var targets = KnownCallbackTargets(apply);
            bool sameArity = targets is { Count: > 0 }
                && targets.All(fun => fun.Clauses.All(row => row.Patterns.Count == apply.Arguments.Count));
            int target = -1;
            if (sameArity && targets is { Count: 1 })
            {
                var definition = targets.Single();
                int first = owner.closures.FindIndex(entry => ReferenceEquals(entry.SourceLambda, definition));
                if (first >= 0 && owner.closures.FindLastIndex(entry => ReferenceEquals(entry.SourceLambda, definition)) == first
                    && owner.closures[first] is { CaptureCount: > 0 } lifted
                    && lifted.Arity == apply.Arguments.Count + lifted.CaptureCount)
                {
                    target = first;
                }
            }

            bool safe = owner.provenCallbackSites.Contains(apply) || sameArity && targets is { Count: > 1 };
            if (target >= 0 || safe || owner.functionOnlyCallbackSites.Contains(apply)
                || !sameArity && targets is { Count: > 0 })
            {
                if (target >= 0)
                {
                    owner.Op(CallFunTyped, BeamWire.UnsignedTag, target);
                }
                else
                {
                    owner.Op(CallFunTyped, AtomTag, owner.Intern(safe ? SafeFunctionCallAtom : UncheckedArityCallAtom));
                }

                owner.Operand(BeamWire.UnsignedTag, apply.Arguments.Count);
                owner.EmitTypedRegister(apply.Arguments.Count, FunTypeBits);

                return;
            }

            owner.Op(CallFun, BeamWire.UnsignedTag, apply.Arguments.Count);
        }
    }
}
