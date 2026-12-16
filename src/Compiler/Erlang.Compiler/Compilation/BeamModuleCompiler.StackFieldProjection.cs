using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action<int>? PlanStackFieldProjection(StackReduction plan, bool states, bool values)
        {
            if (plan.Result is not { } expression || plan.Key is not null
                || parentFunction is not { Arity: ReductionArgumentCount } function)
            {
                return null;
            }

            // A projection may be introduced by an inlined call inside a tuple.
            // Only total operands can move across its exceptional exit.
            var matches = LocalFunctionEntries.Walk(expression).OfType<Expr.Match>().Take(2).ToArray();
            if (matches is not [Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple pattern,
                    Value: Expr.Variable source
                } checkedField]
                || !plan.Values.Any(variable => variable.Name == source.Name)
                || !IndependentVariables(pattern.Items.Skip(pattern.Items is [Erlang.Pattern.Literal { Value: Atom }, ..] ? 1 : 0)
                    .Where(field => !IsEffectWildcard(field)))
                || function.Clauses.FirstOrDefault(row => row.Body is Expr.Sequence
                {
                    Items: [.., Expr.Match { Value: Expr.Sequence { Items: [var read, _] } }, _]
                } && ReferenceEquals(read, plan.Read)) is not { } arm
                || arm.Body is not Expr.Sequence { Items: [.., Expr.Match { Pattern: Erlang.Pattern.Variable output }, _] })
            {
                return null;
            }

            var occupied = arm.Patterns.SelectMany(Semantics.Variables).ToHashSet(StringComparer.Ordinal);
            occupied.Add(output.Name);
            occupied.UnionWith(Semantics.Variables(plan.Read.Pattern));
            if (plan.Pop is { } pop)
            {
                occupied.UnionWith(Semantics.Variables(pop.Pattern));
            }

            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < pattern.Items.Count; i++)
            {
                if (pattern.Items[i] is Erlang.Pattern.Variable field && !IsWildcard(field)
                    && (!occupied.Add(field.Name) || !fields.TryAdd(field.Name, i)))
                {
                    return null;
                }
            }

            var used = new HashSet<string>(StringComparer.Ordinal);
            var selected = new SortedDictionary<int, string>();
            bool checkedScope = false;
            int words = ConsHeapWords;
            int last = plan.Values.Length - 1;
            var locations = new Dictionary<string, int>(StringComparer.Ordinal);
            List<Action> constructors = [];
            int result = -1;
            if (Member(expression, false) is null || !checkedScope || selected.Count == 0 || !used.Add(source.Name))
            {
                return null;
            }

            bool single = last == 0;
            bool takeFirst = used.Contains(plan.Values[0].Name);
            int tail = single ? 3 : takeFirst ? ReductionArgumentCount : 2;
            result = single ? 0 : takeFirst ? 2 : 3;
            int scratch = takeFirst && !single ? ReductionArgumentCount + 1 : ReductionArgumentCount;
            int input = 3;
            List<(int From, int Head, int Tail)> reads = [];
            for (int i = 0; i <= last; i++)
            {
                var variable = plan.Values[i];
                int head = -1;
                if (used.Contains(variable.Name))
                {
                    head = single ? 0 : i == 0 ? 2 : i == last ? 3 : scratch++;
                    locations.Add(variable.Name, head);
                }

                int next = i == last && head < 0 && tail == ReductionArgumentCount ? 3 : tail;
                reads.Add((input, head, next));
                input = next;
            }

            int tuple = locations[source.Name];
            var live = locations.Values.Append(input).ToHashSet();
            int roots = Math.Max(ReductionArgumentCount, live.Max() + 1);
            int temporary = ReductionArgumentCount;
            Atom? tag = pattern.Items is [Erlang.Pattern.Literal { Value: Atom label }, ..] ? label : null;
            int reuse = tag is not null && selected.Count > 1 && !live.Contains(result) ? result : -1;
            int final = reuse < 0 && !live.Contains(result) ? result : tuple;
            foreach (var (position, name) in selected)
            {
                while (live.Contains(temporary))
                {
                    temporary++;
                }

                int register = position == selected.Keys.Last() ? final : reuse >= 0 ? reuse : temporary++;
                reuse = -1;
                if (register >= FirstReservedXRegister)
                {
                    return null;
                }

                locations.Add(name, register);
            }

            if (constructors.Count == 0 && (selected.Count != 1 || final != result)
                || constructors.Count > 1 && final != result)
            {
                return null;
            }

            int type = owner.ReadProjectedArgumentType((function.Name, function.Arity), 3, element: true);

            return mismatch =>
            {
                for (int i = 0; i <= last; i++)
                {
                    var read = reads[i];
                    if (i > 0 || !values)
                    {
                        owner.EmitNonemptyList(read.From, mismatch);
                    }

                    if (read.Head < 0)
                    {
                        owner.Op(GetTail, XRegisterTag, read.From);
                        owner.Operand(XRegisterTag, read.Tail);
                    }
                    else
                    {
                        owner.EmitListParts(
                            read.From,
                            XRegisterTag,
                            read.Head,
                            XRegisterTag,
                            read.Tail
                        );
                    }
                }

                int invalid = Label();
                owner.Op(tag is null ? IsTuple : IsTaggedTuple, LabelTag, invalid);
                if (type == 0)
                {
                    owner.Operand(XRegisterTag, tuple);
                }
                else
                {
                    owner.EmitTypedRegister(tuple, type);
                }

                if (tag is null)
                {
                    owner.Op(TestArity, LabelTag, invalid);
                    owner.Operand(XRegisterTag, tuple);
                }

                owner.Operand(BeamWire.UnsignedTag, pattern.Items.Count);
                if (tag is not null)
                {
                    owner.LiteralOperand(tag);
                }

                EmitOwnedRecordHeap(words, roots);
                foreach (var (position, name) in selected)
                {
                    owner.EmitTuplePart(tuple, position, locations[name]);
                }

                foreach (var construct in constructors)
                {
                    construct();
                }

                owner.Op(PutList, XRegisterTag, result);
                owner.Operand(XRegisterTag, input);
                owner.Operand(XRegisterTag, 3);
                var hd = (Expr.Call)plan.Target.Arguments[0];
                if (!single)
                {
                    owner.EmitCallLine(hd, location);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );
                }

                EmitStackHead(
                    hd,
                    single ? 2 : 0,
                    single && states,
                    single
                );
                EmitPreparedTail(plan.Target, location);
                EmitColumnMatchFailure(
                    invalid,
                    checkedField,
                    XRegisterTag,
                    tuple
                );
            };

            Action? Member(Expr item, bool inScope)
            {
                if (item is Expr.Block block)
                {
                    return Member(block.Body, inScope);
                }
                if (item is Expr.Sequence { Items: [var match, var body] } && ReferenceEquals(match, checkedField))
                {
                    checkedScope = true;

                    return Member(body, true);
                }

                if (item is Expr.Variable variable)
                {
                    if (fields.TryGetValue(variable.Name, out int index))
                    {
                        if (!inScope)
                        {
                            return null;
                        }

                        selected[index] = variable.Name;
                    }
                    else if (plan.Values.Any(value => value.Name == variable.Name))
                    {
                        used.Add(variable.Name);
                    }
                    else
                    {
                        return null;
                    }

                    return () => owner.Operand(XRegisterTag, locations[variable.Name]);
                }

                if (item is Expr.RecordConstruction { Wildcard: null } record)
                {
                    item = RecordExpressions.Create(record);
                }
                if (TryFoldSourceConstant(item, out var literal))
                {
                    return () => owner.LiteralOperand(literal);
                }
                if (item is not Expr.Tuple tupleResult)
                {
                    return null;
                }

                var operands = new List<Action>();
                int initial = constructors.Count;
                int computed = 0;
                foreach (var part in tupleResult.Items)
                {
                    if (!TryFoldSourceConstant(part, out _))
                    {
                        computed++;
                    }
                    if (Member(part, inScope) is not { } operand)
                    {
                        return null;
                    }

                    operands.Add(operand);
                }

                // Keep X0/X2/X3 for a single chain. Other operands of a
                // surrounding constructor must not read the overwritten input.
                if (constructors.Count != initial && computed != 1)
                {
                    return null;
                }

                words += operands.Count + 1;
                constructors.Add(() =>
                {
                    owner.EmitTupleHeader(XRegisterTag, operands.Count, result);
                    foreach (var emit in operands)
                    {
                        emit();
                    }
                });

                return () => owner.Operand(XRegisterTag, result);
            }
        }
    }
}
