using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitIndexedPairFold(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Arity < 6 || function.Arity + 2 >= FirstReservedXRegister
                || function.Clauses is not [
                { Guard: null, Patterns: [_, var nil, var empty, .., Erlang.Pattern.Variable baseAcc] baseInputs, Body: Expr.Variable returned },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable kind,
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable a], Tail: Erlang.Pattern.Variable left },
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable b], Tail: Erlang.Pattern.Variable right },
                        .., Erlang.Pattern.Variable context, Erlang.Pattern.Variable count, Erlang.Pattern.Variable acc] inputs,
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Call combine] } test, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom no }], Body: Expr.Call reject },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom yes }], Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable detail, Value: Expr.List
                                    {
                                        Tail: null, Items: [
                                    .., Expr.Variable index, Expr.Call displayLeft, Expr.Call displayRight]
                                    } info
                                },
                                Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable next, Value: Expr.List
                                    {
                                        Tail: Expr.Variable previous, Items: [
                                    Expr.Case
                                        {
                                            Value: Expr.Variable selector, Clauses: [
                                            {
                                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom bare }],
                                                Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom ordinary }, Expr.Variable value] }
                                            },
                                            {
                                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                                {
                                                    Items: [Erlang.Pattern.Literal { Value: Atom tagged },
                                            Erlang.Pattern.Variable file, Erlang.Pattern.Variable line]
                                                }], Body: Expr.Tuple
                                                {
                                                    Items: [
                                                Expr.Literal { Value: Atom extended }, Expr.List
                                                    {
                                                        Items: [Expr.Variable f, Expr.Variable l],
                                                        Tail: Expr.Variable suffix
                                                    }]
                                                }
                                            }]
                                        }]
                                    }
                                },
                                Expr.Call accepted]
                            }
                        }]
                    } decision
                }]
                || !IsEmptyListPattern(nil) || !IsEmptyListPattern(empty) || IsWildcard(baseAcc) || baseAcc.Name != returned.Name
                || !IndependentVariables(baseInputs.Where((_, i) => i is not (1 or 2)))
                || !IndependentVariables(
                    inputs.Skip(3),
                    kind,
                    a,
                    left,
                    b,
                    right,
                    detail,
                    next,
                    file,
                    line
                ) || inputs.Skip(3).Any(IsWildcard)
                || !DistinctBindings(
                    kind,
                    a,
                    left,
                    b,
                    right,
                    detail,
                    next,
                    file,
                    line
                )
                || !MatchesVariables(combine.Arguments, a, b) || !MatchesVariables(displayLeft.Arguments, a, context)
                || !MatchesVariables(displayRight.Arguments, b, context) || count.Name != index.Name || acc.Name != previous.Name
                || kind.Name != selector.Name || value.Name != detail.Name || suffix.Name != detail.Name || f.Name != file.Name || l.Name != line.Name
                || no.Equals(yes) || !new[] { combine, test, displayLeft, displayRight, reject, accepted }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return false;

            var common = inputs.Skip(3).SkipLast(3).Cast<Erlang.Pattern.Variable>().ToArray();
            if (!MatchesVariables(info.Items.SkipLast(3).ToArray(), common)
                || ReadAdvance(reject, acc) is not { } keep || ReadAdvance(accepted, next) is not { } push)
                return false;

            long? minimum = null;
            if (!HasOnlyLocalCalls(
                function,
                function.Arity,
                (_, call) =>
            {
                if (ReferenceEquals(call, reject) || ReferenceEquals(call, accepted))
                    return true;

                if (call.Arguments[^2] is not Expr.Literal { Value: Integer seed } || seed.Value < 0 || seed.Value > int.MaxValue)
                    return false;

                minimum = Math.Min(minimum ?? long.MaxValue, (long)seed.Value);

                return call.Arguments[0] is Expr.Literal atom && bare.Equals(atom.Value) || call.Arguments[0] is Expr.Tuple
                {
                    Items: [Expr.Literal tag, _, _]
                } && tagged.Equals(tag.Value);
            }
            ) || minimum is null)
                return false;

            int arity = function.Arity;
            int slots = arity + 2;
            int augment = Label();
            int plain = Label();
            int cons = Label();
            int skip = Label();
            int exhausted = Label();
            int bad = Label();
            owner.EmitNonemptyList(1, exhausted);
            owner.EmitListParts(
                1,
                XRegisterTag,
                arity,
                XRegisterTag,
                arity + 1
            );
            owner.EmitNonemptyList(2, failure);
            EmitFrameAllocation(slots, slots);
            SaveOutgoingX(arity, 2);
            SaveOutgoingX(arity + 1, 3);
            for (int i = arity - 1; i >= 3; i--)
                SaveOutgoingX(i, arity + 3 - i);

            SaveOutgoingX(0, slots - 1);
            owner.EmitListParts(
                2,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            ReloadOutgoingY(1, 1);
            owner.MoveToX0(XRegisterTag, arity);
            var at = EmitBranchCall(combine, location);
            at = EmitBranchCall(test, at);
            EmitTagPair(
                0,
                no,
                skip,
                yes,
                augment,
                bad
            );
            Mark(augment);
            ReloadOutgoingY(6, 1);
            ReloadOutgoingY(2, 0);
            ClearDetailSlots(2);
            var previousLine = EmitBranchCall(displayLeft, at);
            ReloadOutgoingY(1, 2);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(6, 1);
            ClearDetailSlots(1);
            owner.MoveToX0(XRegisterTag, 2);
            previousLine = EmitBranchCall(displayRight, previousLine);
            EmitOwnedRecordHeap(info.Items.Count * ConsHeapWords, 1);
            EmitWindowSingleton(XRegisterTag, 0, 0);
            EmitDigitCons(YRegisterTag, 2);
            EmitDigitCons(YRegisterTag, 5);
            for (int i = 7; i < slots - 1; i++)
                EmitDigitCons(YRegisterTag, i);

            owner.Op(IsTuple, LabelTag, plain);
            owner.EmitTypedRegister(slots - 1, AtomTypeBits | TupleTypeBits, registerTag: YRegisterTag);
            EmitOwnedRecordHeap(3 + 2 * ConsHeapWords, 1);
            owner.EmitTuplePart(
                slots - 1,
                1,
                1,
                YRegisterTag
            );
            owner.EmitTuplePart(
                slots - 1,
                2,
                2,
                YRegisterTag
            );
            EmitDigitCons(XRegisterTag, 2);
            EmitDigitCons(XRegisterTag, 1);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(extended.Name)), (XRegisterTag, 0));
            owner.Op(Jump, LabelTag, cons);
            Mark(plain);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(ordinary.Name)), (XRegisterTag, 0));
            Mark(cons);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitRecordCons(YRegisterTag, 4);
            Continue(
                accepted,
                push,
                true,
                previousLine
            );
            Mark(skip);
            Continue(
                reject,
                keep,
                false,
                at
            );
            Mark(exhausted);
            EmitProjectionTest(IsNil, 1, failure);
            EmitProjectionTest(IsNil, 2, failure);
            owner.MoveToX0(XRegisterTag, arity - 1);
            owner.instructions.WriteByte(Return);
            EmitBooleanCaseFailure(bad, CaseSourceLocation(decision));

            return true;

            Expr.Binary? ReadAdvance(Expr.Call call, Erlang.Pattern.Variable output)
            {
                if (call.Module is not null || call.DynamicRemote || call.Function != function.Name || call.Arguments.Count != function.Arity
                    || !MatchesVariables(call.Arguments.SkipLast(2).ToArray(), [kind, left, right, .. common, context])
                    || call.Arguments[^2] is not Expr.Binary
                    {
                        Operator: ErlangOperators.Plus, Left: Expr.Variable old,
                        Right: Expr.Literal { Value: Integer step }
                    } update || old.Name != count.Name || step.Value < 0
                    || call.Arguments[^1] is not Expr.Variable current || current.Name != output.Name)
                    return null;

                return update;
            }

            void Continue(
                Expr.Call call,
                Expr.Binary update,
                bool changed,
                BeamSourceLocation previous
            )
            {
                owner.EmitArithmeticLine(update.SourceLine, ref previous);
                EmitCheckedArithmetic(update.Operator, changed ? 1 : 0);
                owner.EmitTypedRegister(
                    5,
                    IntegerTypeBits,
                    lower: minimum.Value,
                    registerTag: YRegisterTag
                );
                owner.LiteralOperand(((Expr.Literal)update.Right).Value);
                owner.Operand(XRegisterTag, arity - 2);
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(3, 1);
                if (!changed)
                    ReloadOutgoingY(4, arity - 1);

                for (int slot = 6; slot < slots - 1; slot++)
                    ReloadOutgoingY(slot, arity + 3 - slot);

                if (changed)
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        arity - 1
                    );

                ReloadOutgoingY(slots - 1, 0);
                EmitProtectedProjectionTail(call, slots, previous);
            }
        }
    }
}
