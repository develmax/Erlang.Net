using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action? ReadCursorReduction(Clause row, int offset = 0)
        {
            var scope = new CursorBindings();
            for (int i = offset; i < row.Patterns.Count; ++i)
            {
                if (row.Patterns[i] is not Erlang.Pattern.Variable variable || !scope.Bind(variable, i))
                {
                    return null;
                }
            }

            return row is { Guard: null, Body: Expr.Tuple } && ReadCursorExit(row.Body, scope) is { } exit
                ? PlanCursorExit(exit) : null;
        }

        private bool TryEmitAccumulatorScans(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.Arity < 2 || !CanUseEntryTypeFacts()
                || function.Clauses.Count < 2 || function.Clauses.Any(row => row.Patterns.Count != function.Arity))
            {
                return false;
            }

            var rows = function.Clauses;
            int width = function.Arity;
            if (width == 3 && rows is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable key], Tail: Erlang.Pattern.Variable rest },
                    Erlang.Pattern.Variable delimiter, Erlang.Pattern.Variable saved], Body: Expr.Tuple stop
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                    Erlang.Pattern.Variable marker, Erlang.Pattern.Variable buffer], Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Variable first, Expr.Variable second, Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable prior }]
                    } next
                }]
                && DistinctBindings(key, rest, saved) && delimiter.Name == key.Name
                && DistinctBindings(
                    head,
                    tail,
                    marker,
                    buffer
                ) && first.Name == tail.Name && second.Name == marker.Name
                && item.Name == head.Name && prior.Name == buffer.Name && TryResolveOrdinaryCallTarget(next, out _))
            {
                var scope = new CursorBindings();
                if (!scope.Bind(rest, 0) || !scope.Bind(saved, 2)
                    || ReadCursorExit(stop, scope) is not { } exit || PlanCursorExit(exit) is not { } emit)
                {
                    return false;
                }

                int keep = Label();
                owner.EmitNonemptyList(0, failure);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    width,
                    XRegisterTag,
                    0
                );
                owner.Op(ExactEqualTest, LabelTag, keep);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, width);
                emit();
                Mark(keep);
                EmitOwnedRecordHeap(ConsHeapWords, width + 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, width), 2, 2);
                EmitPreparedTail(next, location);

                return true;
            }

            Action? empty = null;
            bool nil = IsEmptyListPattern(rows[0].Patterns[0]);
            if (nil && (empty = ReadCursorReduction(rows[0], 1)) is null)
            {
                return false;
            }

            var rules = rows.Skip(nil ? 1 : 0).SkipLast(1).ToArray();
            Action? prefix = PlanAccumulatorPrefix(function, rules);
            if (prefix is not null)
            {
                rules = rules[2..];
            }
            if (rules.Length == 0)
            {
                return false;
            }

            var table = new Dictionary<Integer, Expr.Call>();
            (long Low, long High, Expr.Call Call)? interval = null;
            foreach (var row in rules)
            {
                if (row.Patterns[0] is not Erlang.Pattern.List { Items: [var pattern], Tail: Erlang.Pattern.Variable suffix }
                    || row.Patterns[1] is not Erlang.Pattern.Variable stack
                    || row.Body is not Expr.Call
                    {
                        Arguments: [Expr.Variable cursor,
                        Expr.List { Items: [var pushed], Tail: Expr.Variable baseList }, ..]
                    } call
                    || cursor.Name != suffix.Name || baseList.Name != stack.Name || !TryResolveOrdinaryCallTarget(call, out _)
                    || !DistinctBindings(suffix, stack) || !IndependentVariables(row.Patterns.Skip(2), suffix, stack)
                    || !MatchesVariables(call.Arguments.Skip(2).ToArray(), row.Patterns.Skip(2).Cast<Erlang.Pattern.Variable>().ToArray()))
                {
                    return false;
                }

                if (pattern is Erlang.Pattern.Literal { Value: Integer literal } && row.Guard is null
                    && pushed is Expr.Literal { Value: Integer same } && literal.Equals(same) && table.TryAdd(literal, call))
                {
                    continue;
                }
                if (rules.Length != 1 || pattern is not Erlang.Pattern.Variable element
                    || IsWildcard(element) || !IndependentVariables(
                        row.Patterns.Skip(2),
                        suffix,
                        stack,
                        element
                    )
                    || pushed is not Expr.Variable current || current.Name != element.Name
                    || row.Guard is not Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var a, Right: var b }
                    || ReadInclusiveListIntegerBound(a, element.Name, true) is not long low
                    || ReadInclusiveListIntegerBound(b, element.Name, false) is not long high || low > high)
                {
                    return false;
                }

                interval = (low, high, call);
            }

            var fallback = ReadCursorReduction(rows[^1]);
            if (fallback is null && rows[^1] is { Guard: null, Body: Expr.Call forward }
                && rows[^1].Patterns.All(pattern => pattern is Erlang.Pattern.Variable)
                && DistinctBindings(rows[^1].Patterns.Cast<Erlang.Pattern.Variable>().ToArray())
                && MatchesVariables(forward.Arguments, rows[^1].Patterns.Cast<Erlang.Pattern.Variable>().ToArray())
                && TryResolveOrdinaryCallTarget(forward, out _))
            {
                fallback = () => EmitPreparedTail(forward, location);
            }
            if (fallback is null || table.Count == 1)
            {
                return false;
            }

            var branches = table.OrderByDescending(row => row.Key.Value).Select(row => (row.Key, row.Value, Target: Label())).ToArray();
            int nilCheck = empty is null ? 0 : owner.nextLabel + (prefix is null ? 0 : 2);
            int end = owner.nextLabel + (prefix is null ? 0 : 2) + (empty is null ? 0 : 1);
            owner.EmitNonemptyList(0, empty is null ? end : nilCheck);
            owner.EmitListParts(
                0,
                XRegisterTag,
                width,
                XRegisterTag,
                width + 1
            );
            prefix?.Invoke();
            if (interval is { } range)
            {
                owner.Op(IsGreaterOrEqual, LabelTag, end);
                owner.Operand(XRegisterTag, width);
                owner.LiteralOperand(new Integer(range.Low));
                owner.Op(IsGreaterOrEqual, LabelTag, end);
                owner.LiteralOperand(new Integer(range.High));
                owner.EmitTypedRegister(width, AnyTypeBits, lower: range.Low);
                Advance(range.Call, () => owner.Operand(XRegisterTag, width));
            }
            else
            {
                owner.EmitMembershipSelect(width, end, branches.Reverse().Select(item => ((Term)item.Key, item.Target)));
                foreach (var branch in branches)
                {
                    Mark(branch.Target);
                    Advance(branch.Value, () => owner.LiteralOperand(branch.Key));
                }
            }
            if (empty is not null)
            {
                Mark(Label());
                owner.EmitNilTest(XRegisterTag, 0, end);
                empty();
            }
            Mark(Label());
            fallback();

            return true;

            void Advance(Expr.Call call, Action element)
            {
                EmitOwnedRecordHeap(ConsHeapWords, width + 2);
                EmitBranchCons(element, 1, 1);
                owner.MoveToX0(XRegisterTag, width + 1);
                EmitPreparedTail(call, location);
            }
        }
    }
}
