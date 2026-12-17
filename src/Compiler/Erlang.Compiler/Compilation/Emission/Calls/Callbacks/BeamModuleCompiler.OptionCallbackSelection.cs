using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record OptionOperand(Term? Literal, Atom? Tag, int Input);

        private bool TryEmitOptionCallbackSelection(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || recursiveClosure is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Variable parent, Erlang.Pattern.Variable x, Erlang.Pattern.Variable y, Erlang.Pattern.Variable mode],
                        Body: Expr.Sequence
                        {
                            Items: [
                        .., Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable handle, Value: Expr.Call
                                {
                                    Arguments: [Expr.Variable main, var value, Expr.List
                                    {
                                        Tail: null, Items: [_, ..,
                                Expr.Tuple { Items: [Expr.Literal { Value: Atom key }, Expr.FunctionReference reference] }]
                                    } options]
                                } create
                            },
                        Expr.Case
                            {
                                Value: Expr.Call test, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal selected], Body: Expr.Sequence
                                    {
                                        Items: [
                                    Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Call getA },
                                    Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: Expr.Call getB },
                                    Expr.Call release, Expr.Call { Arguments: [_, _, _, _, var seed] } commit,
                                    Expr.Binary
                                        {
                                            Operator: ErlangOperators.Send, Left: Expr.Call
                                            {
                                                Function: AutoImportNames.Self, Arguments: []
                                            } self,
                                            Right: Expr.Tuple { Items: [Expr.Literal { Value: Atom message }, Expr.Variable sent] }
                                        } send,
                                    var done]
                                    }
                                },
                                { Guard: null, Patterns: [var other], Body: Expr.Sequence { Items: [Expr.Call cancel, var failed] } }]
                            }]
                        } body
                    }]
                || !DistinctBindings(
                    parent,
                    x,
                    y,
                    mode,
                    handle,
                    first,
                    second
                ) || main.Name != parent.Name
                || !entries.TryGetValue((reference.Name, reference.Arity), out int target) || target <= 0
                || !TryFoldSourceConstant(value, out var argument) || !TryResolveOrdinaryCallTarget(create, out _)
                || !MatchesVariables(test.Arguments, handle) || !TryResolveOrdinaryCallTarget(test, out _)
                || !MatchesVariables(getA.Arguments, handle) || !TryResolveOrdinaryCallTarget(getA, out _)
                || !MatchesVariables(getB.Arguments, handle) || !TryResolveOrdinaryCallTarget(getB, out _)
                || !MatchesVariables(release.Arguments, handle) || !TryResolveOrdinaryCallTarget(release, out _)
                || !MatchesVariables(cancel.Arguments, handle) || !TryResolveOrdinaryCallTarget(cancel, out _)
                || !MatchesVariables(
                    commit.Arguments.Take(4).ToArray(),
                    second,
                    first,
                    mode,
                    parent
                )
                || !TryFoldSourceConstant(seed, out var initial) || !TryResolveOrdinaryCallTarget(commit, out _)
                || !IsWildcard(other) || !owner.ResolvesErlangBif(self) || sent.Name != second.Name
                || !TryFoldSourceConstant(done, out var success) || !TryFoldSourceConstant(failed, out var rejected))
                return false;

            var constants = new Dictionary<string, Term>(StringComparer.Ordinal);
            foreach (var expression in body.Items.SkipLast(2))
            {
                if (expression is not Expr.Match { Pattern: Erlang.Pattern.Variable local, Value: var source }
                    || !DistinctBindings(
                        parent,
                        x,
                        y,
                        mode,
                        handle,
                        first,
                        second,
                        local
                    )
                    || !TryFoldSourceConstant(SubstituteConstants(source, constants), out var folded)
                    || !constants.TryAdd(local.Name, folded))
                    return false;
            }

            var pending = new List<OptionOperand>();
            var consumed = new HashSet<int>();
            foreach (var element in options.Items.SkipLast(1).Reverse())
            {
                if (TryFoldSourceConstant(SubstituteConstants(element, constants), out var constant))
                    pending.Add(new(constant, null, 0));
                else if (element is Expr.Tuple { Items: [Expr.Literal { Value: Atom option }, Expr.Variable v] })
                {
                    int register = v.Name == x.Name ? 1 : v.Name == y.Name ? 2 : -1;
                    if (register < 0 || !consumed.Add(register))
                        return false;

                    pending.Add(new(null, option, register));
                }
                else
                    return false;
            }

            int otherLabel = Label();
            int words = checked(ConsHeapWords * options.Items.Count + 3 * (1 + consumed.Count));
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 4);
            owner.EmitClosureHeap(words, 4, 1);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(3, 2);
            SaveOutgoingX(0, 3);
            owner.EmitDeclaredFunctionReference(reference, target, 0);
            Wrap(key, 0);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, 0);
            for (int i = 0; i < pending.Count; i++)
            {
                var operand = pending[i];
                if (operand.Literal is { } literal)
                {
                    owner.instructions.WriteByte(PutList);
                    owner.LiteralOperand(literal);
                }
                else
                {
                    Wrap(operand.Tag!, operand.Input);
                    owner.Op(PutList, XRegisterTag, operand.Input);
                }

                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, i == pending.Count - 1 ? 2 : 0);
            }

            owner.EmitConstant(argument, 1);
            ReloadOutgoingY(3, 0);
            var at = EmitBranchCall(create, location);
            SaveOutgoingX(0, 1);
            at = EmitBranchCall(test, at);
            owner.Op(ExactEqualTest, LabelTag, otherLabel);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(selected.Value);
            ReloadOutgoingY(1, 0);
            var here = EmitBranchCall(getA, at);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(1, 0);
            here = EmitBranchCall(getB, here);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            here = EmitBranchCall(release, here);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 3);
            owner.EmitConstant(initial, 4);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 1);
            ReloadOutgoingY(0, 0);
            here = EmitBranchCall(commit, here);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 0);
            EmitReceiverSelf(0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(message);
            owner.Operand(YRegisterTag, 0);
            EmitRangeTrim(1, 0);
            owner.EmitArithmeticLine(send.SourceLine, ref here);
            owner.instructions.WriteByte(Send);
            owner.EmitConstant(success, 0);
            owner.EmitFrameReturn(0);
            Mark(otherLabel);
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(4, 0);
            EmitBranchCall(cancel, at);
            owner.EmitConstant(rejected, 0);
            owner.EmitFrameReturn(0);

            return true;

            void Wrap(Atom tag, int register)
            {
                owner.EmitTupleHeader(XRegisterTag, 2, register);
                owner.LiteralOperand(tag);
                owner.Operand(XRegisterTag, register);
            }
        }
    }
}
