using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action? ReadFiniteConvertedArgument(Expr.Case choice, Erlang.Pattern.Variable input)
        {
            if (choice.Value is not Expr.Call inspect || !HasOrdinaryClosedTryTarget(inspect)
                || !MatchesVariables(inspect.Arguments, input) || choice.Clauses.Count < 3)
            {
                return null;
            }

            var conversions = new SortedDictionary<Atom, Action>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var row in choice.Clauses)
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }] } || conversions.ContainsKey(key))
                {
                    return null;
                }

                if (row.Body is Expr.Variable same && same.Name == input.Name)
                {
                    conversions.Add(key, () => ReloadOutgoingY(0, 2));
                }
                else if (row.Body is Expr.Call { Arguments: [Expr.Variable source, ..] } convert
                    && source.Name == input.Name && BindActionCall(ref convert))
                {
                    var suffix = new List<Term>();
                    foreach (var argument in convert.Arguments.Skip(1))
                    {
                        if (!TryFoldSourceConstant(argument, out var constant))
                        {
                            return null;
                        }

                        suffix.Add(constant);
                    }

                    conversions.Add(
                        key,
                        () =>
                    {
                        for (int index = 0; index < suffix.Count; index++)
                        {
                            owner.EmitConstant(suffix[index], index + 1);
                        }

                        ReloadOutgoingY(0, 0);
                        EmitFrameInitialization(0, 1);
                        EmitBranchCall(convert, owner.lastEmittedLine);
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            2
                        );
                    }
                    );
                }
                else
                {
                    return null;
                }
            }

            // The omitted selector key is safe only when every normal local return is covered.
            if (!localFunctions[(inspect.Function, 1)].Clauses.All(clause => Covered(clause.Body)))
            {
                return null;
            }

            return () =>
            {
                int[] labels = conversions.Keys.Select(_ => Label()).Reverse().ToArray();
                int resume = Label();
                owner.MoveToX0(XRegisterTag, 4);
                EmitBranchCall(inspect, owner.lastEmittedLine);
                owner.EmitMembershipSelect(
                    0,
                    labels[0],
                    conversions.Keys.Select((key, index) => ((Term)key, labels[index])).Skip(1),
                    AtomTypeBits
                );
                for (int index = labels.Length - 1; index >= 0; index--)
                {
                    Mark(labels[index]);
                    conversions.Values.ElementAt(index)();
                    if (index != 0)
                    {
                        JumpTo(resume);
                    }
                }

                Mark(resume);
            };

            bool Covered(Expr value) => value switch
            {
                Expr.Literal { Value: Atom constant } => conversions.ContainsKey(constant),
                Expr.Case branch => branch.Clauses.All(arm => Covered(arm.Body)),
                Expr.If conditional => conditional.Clauses.All(arm => Covered(arm.Body)),
                Expr.Sequence { Items: [.., var last] } => Covered(last),
                _ => false
            };
        }

        private bool TryEmitRetainedEventColumns(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 2 || function.Clauses.Count < 2)
            {
                return false;
            }

            var groups = new SortedDictionary<Atom, List<StateEvent>>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable, _]
                        } message, var record]
                    }
                    || ReadEventRecord(record) is not { Alias: { } state } shape)
                {
                    return false;
                }

                if (!groups.TryGetValue(tag, out var rows))
                {
                    rows = [];
                    groups.Add(tag, rows);
                }

                rows.Add(new(
                    row,
                    message,
                    null,
                    state,
                    shape
                ));
            }

            if (groups.Count < 2)
            {
                return false;
            }

            var plans = new List<(Atom Tag, Action Emit)>();
            foreach (var (tag, rows) in groups)
            {
                if (rows.Select(item => (item.Record!.Tag, item.Record!.Count)).Distinct().Count() != 1)
                {
                    return false;
                }

                var arms = new List<Action<int>>();
                foreach (var row in rows)
                {
                    if (ReadRetainedColumn(row, failure, ReferenceEquals(row, rows[^1])) is not { } arm)
                    {
                        return false;
                    }

                    arms.Add(arm);
                }

                plans.Add((tag, () =>
                {
                    for (int i = 0; i < arms.Count; i++)
                    {
                        int rejected = i + 1 < arms.Count ? Label() : failure;
                        arms[i](rejected);
                        if (rejected != failure)
                        {
                            Mark(rejected);
                        }
                    }
                }
                ));
            }

            int[] labels = plans.Select(_ => Label()).Reverse().ToArray();
            owner.EmitTupleCheck(0, 3, failure);
            for (int i = 0; i < 3; i++)
            {
                owner.EmitTuplePart(0, i, i + 2);
            }

            owner.EmitMembershipSelect(2, failure, plans.Select((plan, index) => ((Term)plan.Tag, labels[index])));
            for (int index = labels.Length - 1; index >= 0; index--)
            {
                Mark(labels[index]);
                plans[index].Emit();
            }

            return true;
        }

        private Action<int>? ReadRetainedColumn(StateEvent row, int failure, bool final)
        {
            if (row.Record is not { } record || row.Pattern.Items is not [_, Erlang.Pattern.Variable id, var payload]
                || !DistinctBindings(id, row.State) || !record.Fields.TryGetValue(id.Name, out int identity))
            {
                return null;
            }

            if (final && payload is Erlang.Pattern.Variable extra && DistinctBindings(id, row.State, extra)
                && record.Fields.TryGetValue(extra.Name, out int other) && ReadStateEventResult(row.Row.Body, row.State) is { } direct)
            {
                return _ =>
                {
                    CheckIdentity(failure);
                    owner.EmitTuplePart(1, other, 2);
                    owner.EmitRegisterEquality(2, 4, failure);
                    EmitStateEventResult(direct, 1, 0);
                };
            }

            Action? convert = null;
            Expr.Call call;
            Expr result;
            if (!final && payload is Erlang.Pattern.Literal && row.Row.Body is Expr.Sequence { Items: [Expr.Call { Arguments.Count: 2 } effect, var done] })
            {
                call = effect;
                result = done;
            }
            else if (final && payload is Erlang.Pattern.Variable input
                && row.Row.Body is Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable converted, Value: Expr.Case choice },
                    Expr.Call { Arguments: [_, _, Expr.Variable value] } consume, var reply]
                }
                && DistinctBindings(
                    id,
                    row.State,
                    input,
                    converted
                ) && converted.Name == value.Name
                && !record.Fields.ContainsKey(input.Name) && !record.Fields.ContainsKey(converted.Name)
                && ReadFiniteConvertedArgument(choice, input) is { } prepare)
            {
                call = consume;
                convert = prepare;
                result = reply;
            }
            else
            {
                return null;
            }

            if (!BindActionCall(ref call) || call.Arguments is not [Expr.Variable first, Expr.Variable second, ..]
                || !record.Fields.TryGetValue(first.Name, out int left) || !record.Fields.TryGetValue(second.Name, out int right)
                || ReadStateEventResult(result, row.State) is not { } key)
            {
                return null;
            }

            return miss =>
            {
                int slot = convert is null ? 0 : 1;
                if (payload is Erlang.Pattern.Literal constant)
                {
                    EmitColumnComparison(4, constant.Value, miss);
                }

                CheckIdentity(miss);
                EmitFrameAllocation(convert is null ? 2 : 5, slot + 1);
                if (convert is not null)
                {
                    SaveOutgoingX(4, 0);
                }

                SaveOutgoingX(1, slot);
                convert?.Invoke();
                if (convert is null)
                {
                    owner.EmitTuplePart(1, right, 1);
                }
                else
                {
                    owner.EmitTuplePart(
                        slot,
                        right,
                        1,
                        YRegisterTag
                    );
                }

                owner.EmitTuplePart(
                    slot,
                    left,
                    0,
                    YRegisterTag
                );
                EmitBranchCall(call, owner.lastEmittedLine);
                EmitStateEventResult(key, slot, slot + 1);
            };

            void CheckIdentity(int miss)
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    1,
                    record.Tag,
                    record.Count
                );
                owner.EmitTuplePart(1, identity, 2);
                owner.EmitRegisterEquality(2, 3, miss);
            }
        }
    }
}
