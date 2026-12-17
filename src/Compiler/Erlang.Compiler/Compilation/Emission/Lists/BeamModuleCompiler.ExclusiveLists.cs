using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasNilFoldSeeds(FunctionDefinition function, HashSet<Expr.Call> edges, params int[] columns)
        {
            bool seeded = false;
            bool valid = CanUseEntryTypeFacts() && !owner.IsDeclaredNative((function.Name, function.Arity))
                && HasOnlyLocalCalls(
                    function,
                    function.Arity,
                    (caller, call) =>
                {
                    if (function.Name == caller.Name && function.Arity == caller.Arity)
                    {
                        return edges.Contains(call);
                    }

                    seeded = true;

                    return columns.All(column => ReadTransferredFoldInput(caller, call, column) is { } input
                        && IsNilExpression(input));
                }
                );

            return valid && seeded;
        }

        private void EmitFoldNilTest(int register, int failed)
        {
            owner.Op(IsNil, LabelTag, failed);
            owner.EmitTypedRegister(register, ProperListTypeBits);
        }

        // Keep the partition in registers while accumulating. Only the
        // tagged partition needs a projection. The other path reuses H.
        private bool TryEmitPartitionedRecordResult(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable selector, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable payload] }],
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Variable t1, Expr.Variable unchanged, Expr.List
                                { Items: [Expr.Variable projected], Tail: Expr.Variable before }]
                            } keyed
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable other],
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Variable t2, Expr.List
                                { Items: [Expr.Variable retained], Tail: Expr.Variable old }, Expr.Variable kept]
                            } plain
                        }]
                    }
                },
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable initial, var empty], Body: Expr.Variable done },
                {
                    Guard: null, Patterns: [var end, Erlang.Pattern.Variable main, Erlang.Pattern.Variable extra],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable product, Value: Expr.RecordConstruction { Wildcard: null } record },
                        Expr.Match { Pattern: Erlang.Pattern.Variable pair, Value: Expr.Tuple { Items: [var tag, Expr.Variable inside] } },
                        Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable remainder }]
                    }
                }]
                || !DistinctBindings(
                    head,
                    tail,
                    first,
                    second,
                    payload
                ) || !DistinctBindings(
                    head,
                    tail,
                    first,
                    second,
                    other
                )
                || !DistinctBindings(
                    main,
                    extra,
                    product,
                    pair
                ) || IsWildcard(initial) || selector.Name != head.Name
                || !IsEmptyListPattern(nil) || !IsEmptyListPattern(end) || !IsEmptyListPattern(empty)
                || !HasOrdinaryClosedTryTarget(keyed) || !HasOrdinaryClosedTryTarget(plain)
                || keyed.Function != function.Name || plain.Function != function.Name || t1.Name != tail.Name || t2.Name != tail.Name
                || unchanged.Name != first.Name || before.Name != second.Name || projected.Name != payload.Name
                || retained.Name != other.Name || old.Name != first.Name || kept.Name != second.Name
                || initial.Name != done.Name || inside.Name != product.Name || item.Name != pair.Name || remainder.Name != main.Name
                || !TryFoldSourceConstant(tag, out var wrapper))
            {
                return false;
            }

            var fields = new List<Action>();
            foreach (var part in RecordExpressions.Create(record).Items)
            {
                if (part is Expr.Variable v && v.Name == extra.Name)
                {
                    fields.Add(() => owner.Operand(XRegisterTag, 2));
                }
                else if (TryFoldSourceConstant(part, out var constant))
                {
                    fields.Add(() => owner.LiteralOperand(constant));
                }
                else
                {
                    return false;
                }
            }

            if (!HasNilFoldSeeds(function, new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance) { keyed, plain }, 2))
            {
                return false;
            }

            int fallback = Label();
            int finish = Label();
            int wrap = Label();
            owner.EmitNonemptyList(0, finish);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            EmitDetailRecordTest(
                3,
                2,
                key,
                fallback
            );
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            owner.EmitTuplePart(3, 1, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 2, 2);
            EmitPreparedTail(keyed, location);
            Mark(fallback);
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 1, 1);
            EmitPreparedTail(plain, location);
            Mark(finish);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            EmitFoldNilTest(2, wrap);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(wrap);
            EmitOwnedRecordHeap(fields.Count + 1 + 3 + ConsHeapWords, 3);
            owner.EmitTupleHeader(XRegisterTag, fields.Count);
            foreach (var emit in fields)
            {
                emit();
            }

            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(wrapper);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        // Test the call result in X0 and keep it there until the tuple
        // consumes it. A call in a field or before the tail needs a separate
        // live interval and must use the ordinary call planner.
        private bool TryEmitForwardedTupleResult(FunctionDefinition function)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                        Guard: null, Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable input] } producer,
                            Clauses: [
                            { Patterns: [var empty], Guard: null, Body: var immediate },
                            {
                                Patterns: [Erlang.Pattern.Variable binding], Guard: null,
                                Body: Expr.Call { Arguments: [Expr.Variable context, Expr.Tuple tuple] } tail
                            }
                        ]
                        }
                    }] || !DistinctBindings(a, b, binding) || !IsEmptyListPattern(empty)
                || !TryFoldSourceConstant(immediate, out var answer)
                || !TryResolveOrdinaryCallTarget(producer, out _) || !TryResolveOrdinaryCallTarget(tail, out var module)
                || tail.Module is null && module is not null
                || !(input.Name == a.Name && context.Name == b.Name || input.Name == b.Name && context.Name == a.Name))
            {
                return false;
            }

            Expr.Call? primitive = null;
            var fields = new List<Action>();
            bool used = false;
            foreach (var field in tuple.Items)
            {
                if (field is Expr.Variable variable && variable.Name == binding.Name)
                {
                    fields.Add(() => owner.Operand(XRegisterTag, 0));
                    used = true;
                }
                else if (field is Expr.Variable saved && saved.Name == context.Name)
                {
                    fields.Add(() => owner.Operand(YRegisterTag, 0));
                }
                else if (field is Expr.Call call && primitive is null && IsImmediateBif(call))
                {
                    primitive = call;
                    fields.Add(() => owner.Operand(XRegisterTag, 1));
                }
                else if (TryFoldSourceConstant(field, out var literal))
                {
                    fields.Add(() => owner.LiteralOperand(literal));
                }
                else
                {
                    return false;
                }
            }

            if (!used)
            {
                return false;
            }

            int build = Label();
            EmitFrameAllocation(function.Arity, 1);
            SaveOutgoingX(context.Name == a.Name ? 0 : 1, 0);
            if (input.Name == b.Name)
            {
                owner.MoveToX0(XRegisterTag, 1);
            }

            var previous = EmitBranchCall(producer, location);
            owner.EmitNilTest(XRegisterTag, 0, build);
            owner.EmitConstant(answer, 0);
            owner.EmitFrameReturn(1);
            Mark(build);
            EmitOwnedRecordHeap(fields.Count + 1, 1);
            if (primitive is not null)
            {
                EmitNullaryValue(primitive, 1);
            }

            owner.EmitTupleHeader(XRegisterTag, fields.Count, 1);
            foreach (var emit in fields)
            {
                emit();
            }

            owner.MoveToX0(YRegisterTag, 0);
            EmitClosedAtomTail(tail, 1, previous);

            return true;
        }

        private bool TryEmitExclusiveListResult(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable option, Erlang.Pattern.Variable left, Erlang.Pattern.Variable right],
                    Body: Expr.Case { Value: Expr.Variable selector, Clauses: { Count: >= 3 } branches }
                },
                {
                    Guard: null, Patterns: [var end, Erlang.Pattern.Variable source,
                    Erlang.Pattern.Variable first, Erlang.Pattern.Variable second], Body: Expr.If finish
                }]
                || selector.Name != head.Name || !DistinctBindings(
                    head,
                    tail,
                    option,
                    left,
                    right
                )
                || !DistinctBindings(source, first, second) || !IsEmptyListPattern(end)
                || branches[^1] is not { Guard: null, Patterns: [var any], Body: Expr.Call reject } || !IsWildcard(any)
                || ReadError(
                    reject,
                    head,
                    option,
                    left,
                    right
                ) is not { } bail
                || !Split(
                    finish,
                    first,
                    out var lnil,
                    out var lcons
                )
                || !Split(
                    lnil,
                    second,
                    out var neither,
                    out var onlyRight
                )
                || !Split(
                    lcons,
                    second,
                    out var onlyLeft,
                    out var both
                )
                || neither is not Expr.RecordConstruction { Wildcard: null } initial
                || RecordExpressions.Create(initial).Items is not [Expr.Literal tag, Expr.Variable held, var seed]
                || source.Name != held.Name || !TryFoldSourceConstant(seed, out var missing)
                || ReadFinish(
                    onlyRight,
                    second,
                    3,
                    tag.Value
                ) is not { } finishRight
                || ReadFinish(
                    onlyLeft,
                    first,
                    2,
                    tag.Value
                ) is not { } finishLeft
                || both is not Expr.Call error || ReadError(
                    error,
                    source,
                    first,
                    second
                ) is not { } invalid)
            {
                return false;
            }

            var edges = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            var groups = new SortedDictionary<Atom, Action<int>>(AtomDispatchOrder);
            foreach (var row in branches.SkipLast(1))
            {
                if (row is not
                    {
                        Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable payload]
                        }],
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual or ErlangOperators.NumericEqual,
                            Left: Expr.Variable tested, Right: var literal
                        },
                        Body: Expr.Call { Arguments: [Expr.Variable more, var a, var b, var c] } next
                    }
                    || !DistinctBindings(
                        head,
                        tail,
                        option,
                        left,
                        right,
                        payload
                    ) || more.Name != tail.Name
                    || !HasOrdinaryClosedTryTarget(next) || next.Function != function.Name || !edges.Add(next)
                    || groups.ContainsKey(key))
                {
                    return false;
                }

                if (tested.Name == option.Name && literal is Expr.Literal { Value: Atom empty }
                    && MatchesVariables(
                        [a, b, c],
                        payload,
                        left,
                        right
                    ))
                {
                    groups.Add(
                        key,
                        miss =>
                    {
                        owner.EmitAtomTest(1, empty.Name, miss);
                        owner.MoveRegister(
                            XRegisterTag,
                            6,
                            XRegisterTag,
                            1
                        );
                        EmitPreparedTail(next, location);
                    }
                    );
                }
                else if (IsNilExpression(literal) && a is Expr.Variable same && same.Name == option.Name)
                {
                    bool lhs = tested.Name == right.Name;
                    if (!lhs && tested.Name != left.Name || (lhs ? b : c) is not Expr.List
                        { Items: [Expr.Variable item], Tail: Expr.Variable list }
                        || item.Name != payload.Name || list.Name != (lhs ? left : right).Name
                        || (lhs ? c : b) is not Expr.Variable kept || kept.Name != tested.Name)
                    {
                        return false;
                    }

                    int column = lhs ? 2 : 3;
                    int other = lhs ? 3 : 2;
                    groups.Add(
                        key,
                        miss =>
                    {
                        EmitFoldNilTest(other, miss);
                        EmitOwnedRecordHeap(ConsHeapWords, 7);
                        EmitBranchCons(() => owner.Operand(XRegisterTag, 6), column, column);
                        owner.EmitConstant(Nil.Value, other);
                        EmitPreparedTail(next, location);
                    }
                    );
                }
                else
                {
                    return false;
                }
            }

            if (!HasNilFoldSeeds(
                function,
                edges,
                2,
                3
            ))
            {
                return false;
            }

            int failed = Label();
            int finishLabel = Label();
            int multi = Label();
            int single = Label();
            int conflict = Label();
            owner.EmitNonemptyList(0, finishLabel);
            owner.EmitListParts(
                0,
                XRegisterTag,
                4,
                XRegisterTag,
                0
            );
            owner.EmitTupleCheck(4, 2, failed);
            owner.EmitTuplePart(4, 0, 5);
            owner.EmitTuplePart(4, 1, 6);
            var labels = groups.Keys.Reverse().ToDictionary(key => key, _ => Label());
            owner.EmitMembershipSelect(5, failed, groups.Keys.Select(key => ((Term)key, labels[key])));
            foreach (var (key, emit) in groups.Reverse())
            {
                Mark(labels[key]);
                emit(failed);
            }

            Mark(failed);
            bail();
            Mark(finishLabel);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            EmitFoldNilTest(2, single);
            EmitFoldNilTest(3, multi);
            EmitOwnedRecordHeap(4, 2);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(missing);
            owner.instructions.WriteByte(Return);
            Mark(multi);
            finishRight();
            Mark(single);
            EmitFoldNilTest(3, conflict);
            finishLeft();
            Mark(conflict);
            invalid();

            return true;

            static bool Split(
                Expr test,
                Erlang.Pattern.Variable list,
                out Expr empty,
                out Expr cons
            )
            {
                if (test is Expr.If
                    {
                        Clauses: [
                        {
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual or ErlangOperators.NumericEqual,
                                Left: Expr.Variable variable, Right: var nil
                            }, Body: var yes
                        },
                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var no }]
                    }
                    && variable.Name == list.Name && IsNilExpression(nil))
                {
                    empty = yes;
                    cons = no;

                    return true;
                }

                empty = cons = null!;

                return false;
            }

            Action? ReadError(Expr.Call call, params Erlang.Pattern.Variable[] values)
            {
                if (!HasOrdinaryClosedTryTarget(call)
                    || call.Arguments is not [var line, Expr.Tuple { Items: [var reason, Expr.List { Tail: null } details] }]
                    || !MatchesVariables(details.Items, values) || !TryFoldSourceConstant(line, out var at)
                    || !TryFoldSourceConstant(reason, out var message))
                {
                    return null;
                }

                return () =>
                {
                    EmitOwnedRecordHeap(3 + ConsHeapWords * values.Length, values.Length + 1);
                    for (int i = 3; i >= (values.Length == 4 ? 0 : 1); i--)
                    {
                        EmitBranchCons(() => owner.Operand(XRegisterTag, i == 0 ? 4 : i), i == 3 ? null : 0, 0);
                    }

                    owner.EmitTupleHeader(XRegisterTag, 2, 1);
                    owner.LiteralOperand(message);
                    owner.Operand(XRegisterTag, 0);
                    owner.EmitConstant(at, 0);
                    EmitPreparedTail(call, location);
                };
            }

            Action? ReadFinish(
                Expr body,
                Erlang.Pattern.Variable list,
                int column,
                Term record
            )
            {
                if (body is not Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable pair, Value: Expr.Tuple { Items: [var key, var transform] } },
                    Expr.RecordConstruction { Wildcard: null } result]
                    }
                    || !DistinctBindings(
                        first,
                        second,
                        source,
                        pair
                    ) || !TryFoldSourceConstant(key, out var kind)
                    || RecordExpressions.Create(result).Items is not [Expr.Literal type, Expr.Variable mode, Expr.Variable value]
                    || !record.Equals(type.Value) || mode.Name != source.Name || value.Name != pair.Name)
                {
                    return null;
                }

                var fields = new List<Term>();
                Expr.Call invoke;
                if (transform is Expr.Call ordinary && BindActionCall(ref ordinary)
                    && (ordinary.Module is not null || HasOrdinaryClosedTryTarget(ordinary))
                    && MatchesVariables(ordinary.Arguments, list))
                {
                    invoke = ordinary;
                }
                else if (transform is Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable local, Value: Expr.RecordConstruction { Wildcard: null } create },
                    Expr.Call nested]
                }
                    && DistinctBindings(
                        first,
                        second,
                        source,
                        pair,
                        local
                    )
                    && HasOrdinaryClosedTryTarget(nested) && MatchesVariables(nested.Arguments, list, local))
                {
                    invoke = nested;
                    foreach (var field in RecordExpressions.Create(create).Items)
                    {
                        if (!TryFoldSourceConstant(field, out var constant))
                        {
                            return null;
                        }

                        fields.Add(constant);
                    }
                }
                else
                {
                    return null;
                }

                return () =>
                {
                    EmitFrameAllocation(column + 1, 1, fields.Count == 0 ? 0 : fields.Count + 1);
                    SaveOutgoingX(1, 0);
                    if (fields.Count != 0)
                    {
                        owner.EmitTupleHeader(XRegisterTag, fields.Count, 1);
                        foreach (var part in fields)
                        {
                            owner.LiteralOperand(part);
                        }
                    }

                    owner.MoveToX0(XRegisterTag, column);
                    EmitBranchCall(invoke, location);
                    EmitOwnedRecordHeap(7, 1);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(kind);
                    owner.Operand(XRegisterTag, 0);
                    owner.EmitTupleHeader(XRegisterTag, 3);
                    owner.LiteralOperand(record);
                    owner.Operand(YRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                    owner.EmitFrameReturn(1);
                };
            }
        }
    }
}
