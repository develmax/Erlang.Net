using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDescendingIntervals(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [_, _, _, ..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer exception }],
                    Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } yes }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } no } }])
            {
                return false;
            }
            var ranges = new List<(long Low, long High)>();
            foreach (var row in function.Clauses.SkipLast(2))
            {
                if (row is not { Patterns: [Erlang.Pattern.Variable variable], Body: Expr.Literal literal }
                    || IsWildcard(variable) || !literal.Value.Equals(yes) || CursorBounds(row.Guard, variable) is not { } range
                    || ranges.Count > 0 && ranges[^1].Low <= range.High)
                {
                    return false;
                }
                ranges.Add(range);
            }
            if (exception.Value >= ranges[0].Low || exception.Value <= ranges[1].High)
            {
                return false;
            }
            int[] labels = ranges.Skip(1).Select(_ => Label()).ToArray();
            int accept = Label();
            int exact = Label();
            int miss = Label();
            owner.Op(IsGreaterOrEqual, LabelTag, labels[0]);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(new Integer(ranges[0].Low));
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.GreaterOrEqual, 2));
            owner.LiteralOperand(new Integer(ranges[0].High));
            owner.EmitTypedRegister(0, AnyTypeBits, lower: ranges[0].Low);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            for (int i = 1; i < ranges.Count; ++i)
            {
                var current = ranges[i];
                long upper = ranges[i - 1].Low;
                Mark(labels[i - 1]);
                owner.Op(IsGreaterOrEqual, LabelTag, i == labels.Length ? miss : labels[i]);
                owner.EmitTypedRegister(0, NumberTypeBits, upper: upper);
                owner.LiteralOperand(new Integer(current.Low));
                owner.Op(IsGreaterOrEqual, LabelTag, exact);
                owner.LiteralOperand(new Integer(current.High));
                owner.EmitTypedRegister(
                    0,
                    NumberTypeBits,
                    current.Low,
                    upper
                );
                if (i < labels.Length)
                {
                    JumpTo(accept);
                }
            }
            Mark(accept);
            owner.EmitLiteralReturn(yes);
            Mark(exact);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
            owner.EmitTypedRegister(
                0,
                NumberTypeBits,
                ranges[^1].High,
                ranges[0].Low
            );
            owner.LiteralOperand(exception);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            Mark(miss);
            owner.EmitLiteralReturn(no);

            return true;
        }

        private bool TryEmitNestedCount(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || owner.IsDeclaredNative((function.Name, 1))
                || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable items }],
                    Guard: Expr.Call { Function: AutoImportNames.IsList } guard,
                    Body: Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Call a, Right: Expr.Call b } add
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable ignored], Tail: Erlang.Pattern.Variable rest }],
                    Body: Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Call c, Right: Expr.Literal { Value: Integer step } } inc
                },
                { Guard: null, Patterns: [var empty], Body: Expr.Literal { Value: Integer zero } }]
                || !IsEmptyListPattern(empty) || !DistinctBindings(item, items) || !IndependentVariables([ignored], rest) || IsWildcard(rest)
                || !MatchesVariables(guard.Arguments, item) || !owner.ResolvesErlangBif(guard)
                || !MatchesVariables(a.Arguments, item) || !MatchesVariables(b.Arguments, items) || !MatchesVariables(c.Arguments, rest)
                || new[] { a, b, c }.Any(call => call.Module is not null || call.DynamicRemote || call.Function != function.Name)
                || !entries.ContainsKey((function.Name, 1)) || step.Value.Sign <= 0 || !zero.Value.IsZero)
            {
                return false;
            }
            int simple = Label();
            int end = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.Op(IsList, LabelTag, simple);
            owner.Operand(XRegisterTag, 1);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(a, location);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(b, at);
            owner.EmitArithmeticLine(add.SourceLine, ref at);
            EmitCheckedArithmetic(add.Operator, 1);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                lower: 0,
                registerTag: YRegisterTag
            );
            owner.EmitTypedRegister(0, IntegerTypeBits, lower: 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(simple);
            EmitFrameAllocation(1, 0);
            at = EmitBranchCall(c, location);
            owner.EmitArithmeticLine(inc.SourceLine, ref at);
            EmitCheckedArithmetic(inc.Operator, 1);
            owner.EmitTypedRegister(0, IntegerTypeBits, lower: 0);
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(0);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.EmitLiteralReturn(zero);

            return true;
        }

        private void EmitRetiredBranch(Expr.Call call, int frame, BeamSourceLocation at)
        {
            if (call.Module is null && entries.TryGetValue((call.Function, call.Arguments.Count), out int entry))
            {
                EmitTailLocal(owner.LocalCallTarget(call.Function, call.Arguments.Count, entry), call.Arguments.Count, frame);

                return;
            }

            EmitBranchTail(call, frame, at);
        }

        private bool TryEmitSequenceCursor(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [var empty, Erlang.Pattern.Variable baseAcc],
                    Body: Expr.Tuple { Items: [Expr.Variable result, Expr.List { Items.Count: 0, Tail: null }] }
                }, ..]
                || !IsEmptyListPattern(empty) || IsWildcard(baseAcc) || baseAcc.Name != result.Name)
            {
                return false;
            }

            if (function.Clauses is [_,
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable rest }, Erlang.Pattern.Variable acc],
                    Body: Expr.Case
                    {
                        Value: Expr.Call predicate, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } yes }],
                            Body: Expr.Call { Arguments: [Expr.Variable next, Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable tail }] } loop
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                            Body: Expr.Tuple
                            {
                                Items: [Expr.Variable original,
                                Expr.List { Items: [Expr.Variable first], Tail: Expr.Variable remaining }]
                            }
                        }]
                    }
                }]
                && DistinctBindings(item, rest, acc) && MatchesVariables(predicate.Arguments, item)
                && TryResolveOrdinaryCallTarget(predicate, out _) && HasBooleanExit(predicate, [])
                && TryResolveOrdinaryCallTarget(loop, out _) && next.Name == rest.Name && head.Name == item.Name
                && tail.Name == acc.Name && original.Name == acc.Name && first.Name == item.Name && remaining.Name == rest.Name)
            {
                int stop = Label();
                int end = Label();
                owner.EmitNonemptyList(0, end);
                EmitFrameAllocation(2, 4);
                SaveOutgoingX(1, 2);
                SaveOutgoingX(0, 3);
                owner.EmitListParts(
                    0,
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    0
                );
                ReloadOutgoingY(1, 0);
                var at = EmitBranchCall(predicate, location);
                owner.EmitAtomTest(0, yes.Name, stop);
                EmitOwnedRecordHeap(ConsHeapWords, 0);
                owner.Op(PutList, YRegisterTag, 1);
                owner.Operand(YRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                ReloadOutgoingY(0, 0);
                EmitRetiredBranch(loop, 4, at);
                Mark(stop);
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 2);
                owner.Operand(YRegisterTag, 3);
                owner.EmitFrameReturn(4);
                Finish(end);

                return true;
            }

            if (function.Clauses is not [_,
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal { Value: Integer delimiter }], Tail: Erlang.Pattern.Variable after
                    }, Erlang.Pattern.Variable saved],
                    Body: Expr.Tuple { Items: [Expr.List { Items: [Expr.Literal close], Tail: Expr.Variable a }, Expr.Variable suffix] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal { Value: Integer escape },
                        Erlang.Pattern.Variable value], Tail: Erlang.Pattern.Variable more
                    }, Erlang.Pattern.Variable b],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable onward, Expr.List
                        {
                            Items: [Expr.Variable copy, Expr.Literal quote], Tail: Expr.Variable old
                        }]
                    } pair
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable ch], Tail: Erlang.Pattern.Variable cs },
                        Erlang.Pattern.Variable c], Body: Expr.Call
                        {
                            Arguments: [Expr.Variable advance, Expr.List
                            {
                                Items: [Expr.Variable letter], Tail: Expr.Variable prior
                            }]
                        } push
                }]
                || !DistinctBindings(after, saved) || !DistinctBindings(value, more, b) || !DistinctBindings(ch, cs, c)
                || after.Name != suffix.Name || saved.Name != a.Name || escape.Value <= delimiter.Value
                || onward.Name != more.Name || copy.Name != value.Name || old.Name != b.Name
                || advance.Name != cs.Name || letter.Name != ch.Name || prior.Name != c.Name
                || !TryResolveOrdinaryCallTarget(pair, out _) || !TryResolveOrdinaryCallTarget(push, out _))
            {
                return false;
            }

            int escaped = Label();
            int done = Label();
            int ordinary = Label();
            int nil = Label();
            owner.EmitNonemptyList(0, nil);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.EmitMembershipSelect(2, ordinary, [(delimiter, done), (escape, escaped)]);
            Mark(escaped);
            owner.EmitNonemptyList(0, ordinary);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 2);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            EmitBranchCons(() => owner.LiteralOperand(quote.Value), 1, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 1, 1);
            EmitPreparedTail(pair, location);
            Mark(done);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 2);
            EmitBranchCons(() => owner.LiteralOperand(close.Value), 1, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            Mark(ordinary);
            EmitOwnedRecordHeap(ConsHeapWords, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 1, 1);
            EmitPreparedTail(push, location);
            Finish(nil);

            return true;

            void Finish(int label)
            {
                Mark(label);
                owner.EmitNilTest(XRegisterTag, 0, failure);
                EmitOwnedRecordHeap(3, 2);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(Nil.Value);
                owner.instructions.WriteByte(Return);
            }
        }
    }
}
