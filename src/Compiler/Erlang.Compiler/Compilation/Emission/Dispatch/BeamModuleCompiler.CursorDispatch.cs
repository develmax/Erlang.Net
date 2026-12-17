using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CursorArm(
            Clause Clause,
            Erlang.Pattern.List Input,
            Expr.Call Tail,
            Action<int> Body
        );

        private bool TryEmitCursorDispatch(FunctionDefinition function, int failure)
        {
            int width = function.Arity;
            if (width < 2 || width + 2 >= FirstReservedXRegister || function.Clauses.Count < 4
                || !CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || function.IsInlineFailure
                || function.Clauses[^1] is not { Guard: null } end || !IsEmptyListPattern(end.Patterns[0])
                || !IndependentVariables(end.Patterns.Skip(1)))
            {
                return false;
            }

            bool returnsAccumulator = end.Body is Expr.Variable answer && end.Patterns[^1] is Erlang.Pattern.Variable last
                && !IsWildcard(last) && last.Name == answer.Name;
            Expr.Call? finish = end.Body as Expr.Call;
            if (!returnsAccumulator && (finish is null || finish.Arguments.Count != width
                || !HasOrdinaryClosedTryTarget(finish) || !IsNilExpression(finish.Arguments[0])
                || !MatchesVariables(finish.Arguments.Skip(1).ToArray(), end.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray())))
            {
                return false;
            }

            var keys = new SortedDictionary<long, List<CursorArm>>();
            CursorArm? equal = null;
            CursorArm? other = null;
            var facts = new Dictionary<int, (long? Lower, long? Upper)>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause.Guard is not null || clause.Patterns[0] is not Erlang.Pattern.List
                    { Items.Count: 1 or 2, Tail: Erlang.Pattern.Variable tail } list || IsWildcard(tail)
                    || !IndependentVariables(clause.Patterns.Skip(1), tail)
                    || list.Items.Count == 2 && list.Items[0] is not Erlang.Pattern.Literal
                    || list.Items.Count == 2 && list.Items[1] is not Erlang.Pattern.Literal && !IsEffectWildcard(list.Items[1])
                        && !(list.Items[1] is Erlang.Pattern.Variable ignored && IndependentVariables(clause.Patterns.Skip(1), tail, ignored)
                            && !LocalFunctionEntries.Walk(clause.Body).OfType<Expr.Variable>().Any(v => v.Name == ignored.Name)))
                {
                    return false;
                }

                var args = clause.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
                bool repeat = list.Items[0] is Erlang.Pattern.Variable first && !IsWildcard(first) && first.Name == args[0].Name;
                if (list.Items[0] is Erlang.Pattern.Variable h && (list.Items.Count != 1 || !repeat && !IndependentVariables(args, h, tail)))
                {
                    return false;
                }

                Expr expression = clause.Body;
                Erlang.Pattern.Variable? temp = null;
                Expr? operation = null;
                if (expression is Expr.Sequence { Items: [Expr.Match { Pattern: Erlang.Pattern.Variable local, Value: var value }, var next] })
                {
                    if (IsWildcard(local) || !IndependentVariables(args, local, tail)
                        || list.Items.OfType<Erlang.Pattern.Variable>().Any(variable => variable.Name == local.Name))
                    {
                        return false;
                    }

                    temp = local;
                    operation = value;
                    expression = next;
                }

                if (expression is not Expr.Call call || !HasOrdinaryClosedTryTarget(call)
                    || call.Arguments.Count < 2 || call.Arguments.Count >= FirstReservedXRegister
                    || call.Arguments[0] is not Expr.Variable rest || rest.Name != tail.Name
                    || ReadBody() is not { } emit)
                {
                    return false;
                }

                var arm = new CursorArm(
                    clause,
                    list,
                    call,
                    emit
                );
                if (repeat)
                {
                    if (!ReferenceEquals(clause, function.Clauses[0]) || !Prove(1))
                    {
                        return false;
                    }

                    equal = arm;
                }
                else if (list.Items[0] is Erlang.Pattern.Literal { Value: Integer number }
                    && number.Value >= int.MinValue && number.Value <= int.MaxValue)
                {
                    long key = (long)number.Value;
                    if (!keys.TryGetValue(key, out var group))
                    {
                        keys[key] = group = [];
                    }
                    group.Add(arm);
                }
                else if (list.Items[0] is Erlang.Pattern.Variable && ReferenceEquals(clause, function.Clauses[^2]))
                {
                    other = arm;
                }
                else
                {
                    return false;
                }

                int Index(Expr.Variable variable) => Array.FindIndex(args, p => !IsWildcard(p) && p.Name == variable.Name) + 1;

                Action<int>? ReadBody()
                {
                    var inputs = new List<(int Destination, int Source)>();
                    var constants = new List<(int Destination, Term Value)>();
                    var results = new List<int>();
                    for (int i = 1; i < call.Arguments.Count; i++)
                    {
                        var arg = call.Arguments[i];
                        if (arg is Expr.Variable reference && reference.Name == temp?.Name)
                        {
                            results.Add(i);
                        }
                        else if (arg is Expr.Variable reg && Index(reg) is > 0 and var source)
                        {
                            inputs.Add((i, source));
                        }
                        else if (arg is Expr.Literal constant)
                        {
                            constants.Add((i, constant.Value));
                        }
                        else if (operation is null && arg is Expr.Binary or Expr.Call or Expr.List)
                        {
                            operation = arg;
                            results.Add(i);
                        }
                        else
                        {
                            return null;
                        }
                    }

                    if (operation is null)
                    {
                        return after =>
                        {
                            Moves(after);
                            EmitPreparedTail(call, location);
                        };
                    }

                    if (results.Count == 0)
                    {
                        return null;
                    }

                    if (operation is Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable old }
                        && results is [1] && Index(old) == 1 && list.Items is [Erlang.Pattern.Variable head]
                        && !IsWildcard(head) && head.Name == item.Name && inputs.All(pair => pair.Source != 1))
                    {
                        return _ =>
                        {
                            EmitOwnedRecordHeap(ConsHeapWords, width + 1);
                            EmitListCell(
                                XRegisterTag,
                                width,
                                XRegisterTag,
                                1
                            );
                            Moves(0);
                            EmitPreparedTail(call, location);
                        };
                    }

                    if (operation is Expr.Call { Arguments: [Expr.Variable parameter] } unary && HasOrdinaryClosedTryTarget(unary)
                        && Index(parameter) is > 0 and var operand && list.Items.Count == 1)
                    {
                        return _ =>
                        {
                            var saved = inputs.Select(m => m.Source).Distinct().OrderDescending().Prepend(0).ToArray();
                            EmitFrameAllocation(width, saved.Length);
                            for (int j = 0; j < saved.Length; j++)
                            {
                                SaveOutgoingX(saved[j], j);
                            }
                            owner.MoveToX0(XRegisterTag, operand);
                            var at = EmitBranchCall(unary, location);
                            owner.EmitOrderedTailMoves(
                                results.Select(d => (d, 0)).ToList(),
                                constants,
                                inputs.Select(pair => (pair.Destination, Array.IndexOf(saved, pair.Source))).Append((0, 0)).ToList()
                            );
                            EmitBranchTail(call, saved.Length, at);
                        };
                    }

                    if (operation is not Expr.Binary
                        {
                            Operator: ErlangOperators.Plus, Left: Expr.Variable left,
                            Right: Expr.Literal { Value: Integer increment }
                        } add || Index(left) is not (> 0 and var input)
                        || !Prove(input))
                    {
                        return null;
                    }

                    int destination = results.LastOrDefault(value => value < width && inputs.All(move => move.Source != value));
                    if (destination == 0)
                    {
                        return null;
                    }

                    if (list.Items is [_, Erlang.Pattern.Literal] && (input != destination || results.Count != 1))
                    {
                        return null;
                    }

                    foreach (int copy in results.Where(value => value != destination))
                    {
                        inputs.Add((copy, destination));
                    }

                    return after =>
                    {
                        var line = location;
                        EmitCursorArithmetic(add, Math.Max(width, after + 1), ref line);
                        var bounds = facts[input];
                        owner.EmitTypedRegister(
                            input,
                            IntegerTypeBits,
                            bounds.Lower,
                            bounds.Upper
                        );
                        owner.LiteralOperand(increment);
                        owner.Operand(XRegisterTag, destination);
                        Moves(after);
                        EmitPreparedTail(call, line);
                    };

                    void Moves(int after)
                    {
                        var moves = inputs.Where(pair => pair.Source != pair.Destination).ToList();
                        if (after != 0)
                        {
                            moves.Add((0, after));
                        }

                        owner.EmitOrderedTailMoves(moves, constants);
                    }
                }
            }

            if (keys.Count < 2 || other is null || keys.Values.Any(group =>
                group is not [{ Input.Items.Count: 1 }] and not [{ Input.Items: [_, Erlang.Pattern.Variable or Erlang.Pattern.Any] }]
                and not [{ Input.Items: [_, Erlang.Pattern.Literal] }, { Input.Items.Count: 1 }]))
            {
                return false;
            }

            bool IsFinish(CursorArm arm) => finish is not null && arm.Tail.Function == finish.Function
                && arm.Tail.Arguments.Count == width && arm.Clause.Body is Expr.Call
                && MatchesVariables(arm.Tail.Arguments.Skip(1).ToArray(), arm.Clause.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray());
            if (!returnsAccumulator && (keys.Values.Any(group => group.Any(x => !IsFinish(x))) || equal is not null))
            {
                return false;
            }

            // For an optional second symbol the mismatch must still see the
            // original tail. Reuse only parameters dead on both outgoing edges.
            var scratch = new Dictionary<long, (int Head, int Tail)>();
            foreach (var (key, group) in keys.Where(pair => pair.Value.Count == 2))
            {
                var free = Enumerable.Range(1, width - 1).Where(i => group.All(arm =>
                    !LocalFunctionEntries.Walk(arm.Clause.Body).OfType<Expr.Variable>().Any(x =>
                        x.Name == ((Erlang.Pattern.Variable)arm.Clause.Patterns[i]).Name))).ToArray();
                scratch[key] = (free.FirstOrDefault(width), free.Skip(1).FirstOrDefault(free.Length == 0 ? width + 1 : width));
            }

            int select = equal is null ? 0 : Label();
            var targets = new Dictionary<long, (int Entry, int Retry)>();
            foreach (var (key, group) in keys.Reverse())
            {
                targets[key] = (IsFinish(group[0]) && group.Count == 1 ? 0 : Label(),
                    group.Count == 2 && !IsFinish(group[1]) ? Label() : 0);
            }

            int fallback = Label();
            int empty = Label();
            int shared = finish is null ? 0 : Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                width,
                XRegisterTag,
                0
            );
            if (equal is not null)
            {
                owner.Op(ExactEqualTest, LabelTag, select);
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    facts[1].Lower,
                    facts[1].Upper
                );
                owner.Operand(XRegisterTag, width);
                equal.Body(0);
                Mark(select);
            }

            owner.Op(SelectValue, XRegisterTag, width);
            owner.Operand(LabelTag, fallback);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, keys.Count * 2);
            foreach (var key in keys.Keys)
            {
                owner.LiteralOperand(((Erlang.Pattern.Literal)keys[key][0].Input.Items[0]).Value);
                int target = targets[key].Entry;
                owner.Operand(LabelTag, target == 0 ? shared : target);
            }

            foreach (var (key, group) in keys.Reverse())
            {
                var (entry, retry) = targets[key];
                if (entry == 0)
                {
                    continue;
                }

                Mark(entry);
                if (group[0].Input.Items is [_, Erlang.Pattern.Literal symbol])
                {
                    int miss = retry == 0 ? shared : retry;
                    var (head, tail) = scratch[key];
                    owner.EmitNonemptyList(0, miss);
                    owner.EmitListParts(
                        0,
                        XRegisterTag,
                        head,
                        XRegisterTag,
                        tail
                    );
                    owner.Op(ExactEqualTest, LabelTag, miss);
                    owner.Operand(XRegisterTag, head);
                    owner.LiteralOperand(symbol.Value);
                    group[0].Body(tail);
                    if (retry != 0)
                    {
                        Mark(retry);
                        group[1].Body(0);
                    }
                }
                else
                {
                    if (group[0].Input.Items.Count == 2)
                    {
                        owner.EmitNonemptyList(0, fallback);
                        owner.Op(GetTail, XRegisterTag, 0);
                        owner.Operand(XRegisterTag, 0);
                    }
                    group[0].Body(0);
                }
            }

            Mark(fallback);
            other.Body(0);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            if (finish is null)
            {
                owner.MoveToX0(XRegisterTag, width - 1);
                owner.instructions.WriteByte(Return);
            }
            else
            {
                Mark(shared);
                EmitPreparedTail(finish, location);
            }

            return true;

            bool Prove(int index)
            {
                if (facts.ContainsKey(index))
                {
                    return true;
                }
                if (ReadCursorRange(function, index) is not { } range)
                {
                    return false;
                }

                facts.Add(index, range);

                return true;
            }
        }
    }
}
