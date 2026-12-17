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

        // beam_ssa_codegen:fun_call_tag uses 'safe' when the arity is
        // fixed but the target is not. A single target may instead carry
        // a local label. Keep that case in the existing call path.
        private bool HasMultipleKnownCallbackTargets(Expr.Apply apply)
        {
            if (parentFunction is not { } parent || recursiveClosure is not null
                || apply.Function is not Expr.Variable parameter || !CanUseEntryTypeFacts())
            {
                return false;
            }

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
                    return false;
                }

                var targets = new HashSet<Expr.Fun>(ReferenceEqualityComparer.Instance);

                return HasClosedRelayedInputs(
                    parent,
                    input,
                    (_, site, column) =>
                {
                    if (site.Arguments[column] is not Expr.Fun { Clauses.Count: > 0 } literal
                        || literal.Clauses.Any(row => row.Patterns.Count != apply.Arguments.Count))
                    {
                        return false;
                    }

                    targets.Add(literal);

                    return true;
                }
                ) && targets.Count > 1;
            }

            return false;
        }

        private void EmitFunctionValueCallOpcode(Expr.Apply apply)
        {
            var previous = location;
            owner.EmitArithmeticLine(apply.SourceLine, ref previous);
            bool safe = owner.provenCallbackSites.Contains(apply) || HasMultipleKnownCallbackTargets(apply);
            if (safe || owner.functionOnlyCallbackSites.Contains(apply))
            {
                owner.Op(CallFunTyped, AtomTag, owner.Intern(safe ? SafeFunctionCallAtom : UncheckedArityCallAtom));
                owner.Operand(BeamWire.UnsignedTag, apply.Arguments.Count);
                owner.EmitTypedRegister(apply.Arguments.Count, FunTypeBits);

                return;
            }

            owner.Op(CallFun, BeamWire.UnsignedTag, apply.Arguments.Count);
        }
    }
}
