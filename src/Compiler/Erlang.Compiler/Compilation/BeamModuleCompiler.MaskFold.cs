using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MaskRow(
            Expr.Call Call,
            Expr.Binary Operation,
            Integer Bits,
            List<(long Low, long High)> Intervals
        );

        private sealed record MaskStop(Integer Key, Expr.Call Call, Term? Separator);

        private sealed record MaskFold(
            MaskRow First,
            MaskRow Next,
            MaskStop[] Stops,
            long Maximum
        );

        // A zero seed, monotone bor updates and resets to zero bound every
        // possible mask by the union of all contributions. Require closed
        // callers, since a single unknown entry invalidates both projections.
        private MaskFold? ReadMaskFold(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 5 || function.Clauses.Count < 5
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.Variable rest, Erlang.Pattern.Variable part, Erlang.Pattern.Variable flags,
                    Erlang.Pattern.Variable parts, Erlang.Pattern.Variable masks],
                    Body: Expr.Tuple { Items: [Expr.Variable remaining, var outParts, var outFlags] }
                }
                || !DistinctBindings(
                    rest,
                    part,
                    flags,
                    parts,
                    masks
                ) || rest.Name != remaining.Name
                || !IsCons(outParts, part, parts) || !IsCons(outFlags, flags, masks)
                || ReadRange(function.Clauses[0]) is not { Intervals: [var initial] } first
                || ReadRange(function.Clauses[1]) is not { } next || next.Intervals[^1].Low <= initial.High)
            {
                return null;
            }

            var stops = new SortedDictionary<System.Numerics.BigInteger, MaskStop>();
            foreach (var row in function.Clauses.Skip(2).SkipLast(1))
            {
                if (row is not
                    {
                        Patterns: [
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Integer key }], Tail: Erlang.Pattern.Variable tail },
                    Erlang.Pattern.Variable current, Erlang.Pattern.Variable mask, Erlang.Pattern.Variable values,
                    Erlang.Pattern.Variable states],
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable tested,
                            Right: Expr.Literal { Value: Integer zero }
                        },
                        Body: Expr.Call { Arguments: [Expr.Variable suffix, var update, var bits, var chunks, var history] } call
                    }
                    || !DistinctBindings(
                        tail,
                        current,
                        mask,
                        values,
                        states
                    ) || !Self(call) || key.Value >= initial.Low
                    || tested.Name != mask.Name || !zero.Value.IsZero || suffix.Name != tail.Name)
                {
                    return null;
                }

                Term? separator;
                if (update is Expr.List { Items: [Expr.Literal literal], Tail: Expr.Variable keep }
                    && key.Equals(literal.Value) && keep.Name == current.Name && MatchesVariables(
                        [bits, chunks, history],
                        mask,
                        values,
                        states
                    ))
                {
                    separator = null;
                }
                else if (IsNilExpression(update) && IsZero(bits) && IsCons(history, mask, states)
                    && chunks is Expr.List { Items: [var tag, Expr.Variable item], Tail: Expr.Variable previous }
                    && item.Name == current.Name && previous.Name == values.Name && TryFoldSourceConstant(tag, out var constant))
                {
                    separator = constant;
                }
                else
                {
                    return null;
                }

                if (!stops.TryAdd(key.Value, new MaskStop(key, call, separator)))
                {
                    return null;
                }
            }

            bool seeded = false;
            if (!HasOnlyLocalCalls(function, 5, Accept) || !seeded)
            {
                return null;
            }

            return new MaskFold(
                first,
                next,
                stops.Values.Reverse().ToArray(),
                (long)(first.Bits.Value | next.Bits.Value)
            );

            bool Accept(FunctionDefinition caller, Expr.Call call)
            {
                if (ReferenceEquals(call, first.Call) || ReferenceEquals(call, next.Call)
                    || stops.Values.Any(stop => ReferenceEquals(call, stop.Call)))
                {
                    return true;
                }

                if (!IsZero(call.Arguments[2]) || !IsNilExpression(call.Arguments[4]))
                {
                    return false;
                }

                seeded = true;

                return true;
            }

            bool Self(Expr.Call call) => call.Function == function.Name && HasOrdinaryClosedTryTarget(call);

            static bool IsZero(Expr expression) => expression is Expr.Literal { Value: Integer value } && value.Value.IsZero;

            static bool IsCons(Expr expression, Erlang.Pattern.Variable head, Erlang.Pattern.Variable tail) =>
                expression is Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable more }
                && item.Name == head.Name && more.Name == tail.Name;

            MaskRow? ReadRange(Clause row)
            {
                if (row is not
                    {
                        Patterns: [
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Variable ch], Tail: Erlang.Pattern.Variable tail },
                    Erlang.Pattern.Variable cur, Erlang.Pattern.Variable state, Erlang.Pattern.Variable values,
                    Erlang.Pattern.Variable states], Guard: { } guard,
                        Body: Expr.Call
                        {
                            Arguments: [Expr.Variable suffix, var append,
                    Expr.Binary
                            {
                                Operator: ErlangOperators.BitwiseOr, Left: Expr.Variable prior,
                                Right: Expr.Literal { Value: Integer add }
                            } op, Expr.Variable a, Expr.Variable b]
                        } call
                    }
                    || !DistinctBindings(
                        ch,
                        tail,
                        cur,
                        state,
                        values,
                        states
                    )
                    || !Self(call) || suffix.Name != tail.Name || !IsCons(append, ch, cur) || state.Name != prior.Name
                    || values.Name != a.Name || states.Name != b.Name || add.Value.Sign < 0
                    || add.Value > BeamBinaryExtractRangeLimits.MaximumEncodedInteger)
                {
                    return null;
                }

                IEnumerable<Expr> choices = guard is Expr.GuardAlternatives alternatives ? alternatives.Items : [guard];
                var intervals = new List<(long Low, long High)>();
                foreach (var choice in choices)
                {
                    if (!ReadDescendingInterval(choice, ch.Name, intervals))
                    {
                        return null;
                    }
                }

                return intervals.Count == 0 ? null : new MaskRow(
                    call,
                    op,
                    add,
                    intervals
                );
            }
        }

        private bool TryEmitMaskFold(FunctionDefinition function)
        {
            if (ReadMaskFold(function) is not { } flow)
            {
                return false;
            }

            int stop = Label();
            int high = Label();
            int punctuation = Label();
            int match = Label();
            EmitProjectList(
                0,
                5,
                6,
                stop
            );
            var initial = flow.First.Intervals[0];
            owner.Op(IsGreaterOrEqual, LabelTag, punctuation);
            owner.Operand(XRegisterTag, 5);
            owner.LiteralOperand(Term.I(initial.Low));
            owner.Op(IsGreaterOrEqual, LabelTag, high);
            owner.LiteralOperand(Term.I(initial.High));
            owner.EmitTypedRegister(5, AnyTypeBits, lower: initial.Low);
            Apply(flow.First);

            // Failed upper bound includes non-numbers until the next
            // failed lower comparison. From that edge both bounds hold.
            Mark(high);
            long? upper = null;
            for (int i = 0; i < flow.Next.Intervals.Count; i++)
            {
                var (low, top) = flow.Next.Intervals[i];
                bool last = i + 1 == flow.Next.Intervals.Count;
                int miss = last ? punctuation : Label();
                int type = upper.HasValue ? NumberTypeBits : AnyTypeBits;
                owner.Op(IsGreaterOrEqual, LabelTag, miss);
                owner.EmitTypedRegister(
                    5,
                    type,
                    initial.High,
                    upper
                );
                owner.LiteralOperand(Term.I(low));
                owner.Op(IsGreaterOrEqual, LabelTag, stop);
                owner.LiteralOperand(Term.I(top));
                owner.EmitTypedRegister(
                    5,
                    type,
                    low,
                    upper
                );
                if (!last)
                {
                    JumpTo(match);
                    Mark(miss);
                }

                upper = low;
            }

            Mark(match);
            Apply(flow.Next);

            Mark(punctuation);
            var blocks = flow.Stops.Select(item => (Stop: item, Entry: Label())).ToArray();
            owner.instructions.WriteByte(SelectValue);
            owner.EmitTypedRegister(5, NumberTypeBits, upper: upper);
            owner.EmitMembershipSelectTable(stop, blocks.Reverse().Select(block => ((Term)block.Stop.Key, block.Entry)).ToArray());
            foreach (var (item, entry) in blocks)
            {
                Mark(entry);
                owner.Op(ExactNotEqualTest, LabelTag, stop);
                EmitMask();
                owner.LiteralOperand(Term.I(0));
                if (item.Separator is { } literal)
                {
                    EmitOwnedRecordHeap(3 * ConsHeapWords, 7);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 3, 0);
                    EmitBranchCons(() => owner.LiteralOperand(literal), 0, 0);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 4, 4);
                    owner.EmitConstant(Term.I(0), 2);
                    owner.EmitConstant(Nil.Value, 1);
                    owner.Op(Move, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 3);
                    Resume(item.Call);
                }
                else
                {
                    EmitOwnedRecordHeap(ConsHeapWords, 7);
                    EmitBranchCons(() => owner.LiteralOperand(item.Key), 1, 1);
                    Resume(item.Call);
                }
            }

            Mark(stop);
            EmitOwnedRecordHeap(4 + 2 * ConsHeapWords, 5);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 3, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 4, 2);
            owner.EmitTagMatchTuple(
                0,
                (XRegisterTag, 0),
                (XRegisterTag, 1),
                (XRegisterTag, 2)
            );
            owner.instructions.WriteByte(Return);

            return true;

            void EmitMask() => owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                0,
                flow.Maximum
            );

            void Apply(MaskRow row)
            {
                var at = location;
                owner.EmitArithmeticLine(row.Operation.SourceLine, ref at);
                EmitCheckedArithmetic(row.Operation.Operator, 7);
                EmitMask();
                owner.LiteralOperand(row.Bits);
                owner.Operand(XRegisterTag, 2);
                EmitOwnedRecordHeap(ConsHeapWords, 7);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 5), 1, 1);
                Resume(row.Call);
            }

            void Resume(Expr.Call call)
            {
                owner.MoveToX0(XRegisterTag, 6);
                EmitPreparedTail(call, location);
            }
        }
    }
}
