using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitAliasCallRows(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Arity < 2
                || function.Arity >= FirstReservedXRegister || function.Clauses is not
                [
                { Guard: null, Patterns: [AliasPattern pattern, ..], Body: Expr.Call direct } first,
                { Guard: null } other
                ] || !TryReadPatternAlias(pattern, out var binding, out var shape)
                || shape is not Erlang.Pattern.Literal { Value: Atom known }
                || first.Patterns.Skip(1).Any(input => input is not Erlang.Pattern.Variable)
                || !HasUnconditionalParameters(other))
            {
                return false;
            }

            Erlang.Pattern.Variable[] bound = [binding, .. first.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>()];
            var inputs = other.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(bound) || inputs.Any(IsWildcard))
            {
                return false;
            }

            // The first module expression is an atom on this edge. Keep the
            // second module dynamic, and save only the returned argument.
            if (known.Name != ErlangModuleNames.Module && direct.DynamicRemote && ReadForwardedMember(direct, bound) is { } member
                && other.Body is Expr.Sequence { Items: [Expr.Call indirect, Expr.Variable result] }
                && ReadForwardedMember(indirect, inputs) is { } fallback
                && Array.FindIndex(inputs, parameter => parameter.Name == result.Name) is var saved && saved >= 0)
            {
                int alternate = Label();
                owner.EmitAtomTest(0, known.Name, alternate);
                for (int index = 1; index < bound.Length; index++)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        index,
                        XRegisterTag,
                        index - 1
                    );
                }

                owner.EmitCallLine(direct, location);
                owner.Op(TailExternalCall, BeamWire.UnsignedTag, bound.Length - 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(known.Name, member.Name, bound.Length - 1));
                Mark(alternate);
                EmitFrameAllocation(inputs.Length, 1);
                SaveOutgoingX(saved, 0);
                EmitModuleRotation(fallback, inputs.Length);
                owner.EmitCallLine(indirect, location);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, inputs.Length - 1);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);

                return true;
            }

            if (bound.Length != 2 || direct.Arguments is not
                [
                    var name, var a, Expr.List { Items: [Expr.Variable fixedHead, Expr.Variable firstTail], Tail: null }, var b
                ] || fixedHead.Name != binding.Name || firstTail.Name != bound[1].Name
                || other.Body is not Expr.Call
                {
                    Arguments: [var c, Expr.List { Items: [Expr.Variable head, Expr.Variable tail], Tail: null }, var d]
                } ordinary || head.Name != inputs[0].Name || tail.Name != inputs[1].Name
                || !TryResolveOrdinaryCallTarget(direct, out var fixedModule)
                || !TryResolveOrdinaryCallTarget(ordinary, out var variableModule)
                || !AttributeLiteral.TryNormalizeConstant(name, out Term folded, new Dictionary<string, Term> { [binding.Name] = known })
                || !TryFoldSourceConstant(a, out var fixedFirst) || !TryFoldSourceConstant(b, out var fixedLast)
                || !TryFoldSourceConstant(c, out var plainFirst) || !TryFoldSourceConstant(d, out var plainLast))
            {
                return false;
            }

            int next = Label();
            owner.EmitAtomTest(0, known.Name, next);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 0);
            EmitBranchCons(() => owner.LiteralOperand(known), 0, 2);
            owner.EmitConstant(fixedFirst, 1);
            owner.EmitConstant(fixedLast, 3);
            owner.EmitConstant(folded, 0);
            EmitPreparedTail(direct with { Module = fixedModule }, location);
            Mark(next);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
            owner.EmitConstant(plainLast, 2);
            owner.EmitConstant(plainFirst, 0);
            EmitPreparedTail(ordinary with { Module = variableModule }, location);

            return true;
        }

        private static Atom? ReadForwardedMember(Expr.Call call, Erlang.Pattern.Variable[] inputs) =>
            call is
            {
                DynamicRemote: true, Arguments: [
                    Expr.Variable module, Expr.Literal { Value: Atom function }, Expr.List { Tail: null } arguments
                ]
            } && module.Name == inputs[0].Name && MatchesVariables(arguments.Items, inputs[1..]) ? function : null;

        private void EmitModuleRotation(Atom method, int count)
        {
            owner.EmitConstant(method, count);
            for (int register = 2; register < count; register++)
            {
                owner.Op(Swap, XRegisterTag, register);
                owner.Operand(XRegisterTag, register - 1);
            }

            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, count - 1);
        }

        private bool TryEmitClosedCallbackArgument(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [{ Guard: null } clause]
                || !HasUnconditionalParameters(clause))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (parameters.Any(IsWildcard))
            {
                return false;
            }

            var bindings = parameters.ToDictionary(parameter => parameter.Name, _ => (Term)Nil.Value);
            if (parameters.Length != 2 || clause.Body is not Expr.Try
                {
                    After: null, Body: Expr.Call read,
                    Clauses: [{ Guard: null, Patterns: [Erlang.Pattern.Variable value], Body: Expr.Variable returned }],
                    Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Literal reason, var ignored]
                            }],
                            Body: Expr.Call
                            {
                                DynamicRemote: true,
                                Arguments: [
                                Expr.Variable target, Expr.Literal { Value: Atom member },
                                Expr.List { Tail: null, Items: [Expr.Fun { SelfName: null } fold, var initial, Expr.Variable data] }
                            ]
                            } fallback
                        }]
                } || !DistinctBindings([.. parameters, value]) || returned.Name != value.Name || !IsWildcard(ignored)
                || ReadForwardedMember(read, parameters) is not { } method || target.Name != parameters[0].Name
                || data.Name != parameters[1].Name || ClosureCaptures.Capture(fold, bindings).Count != 0
                || !TryFoldSourceConstant(initial, out var seed))
            {
                return false;
            }

            const int token = 2;
            int handler = Label();
            int propagate = Label();
            EmitBranchFrame(2, 0, 1);
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            EmitModuleRotation(method, 2);
            owner.EmitCallLine(read, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 1);
            owner.Op(TryEnd, YRegisterTag, token);
            owner.EmitFrameReturn(3);
            Mark(handler);
            EmitCaughtClass(token, kind, propagate);
            owner.Op(ExactEqualTest, LabelTag, propagate);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(reason.Value);
            owner.EmitClosureAllocation(0, 0, 1);
            EmitGeneralClosure(fold, heapChecked: true);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 3);
            owner.EmitConstant(member, 4);
            owner.EmitConstant(seed, 1);
            owner.EmitCallLine(fallback, CallLocation(read, location));
            owner.Op(TailDynamicApply, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 3);
            EmitPropagatedCatch(propagate);

            return true;
        }
    }
}
