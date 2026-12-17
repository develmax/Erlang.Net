using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A private list fold can carry a separate result marker, or it
        // can finish by writing the reversed list into its accumulator.
        // In either case the entire head remains available for rejection.
        private bool TryEmitTaggedAccumulatorFold(FunctionDefinition function, int failure)
        {
            bool marked = function.Arity == 5;
            int cursor = marked ? 0 : 1;
            int state = marked ? 3 : 0;
            int head = function.Arity;
            int tag = head + 1;
            int payload = tag + 1;
            int temporary = marked ? 4 : tag;
            if (recursiveClosure is not null || function.Arity is not (3 or 5)
                || function.Clauses.Count != (marked ? 3 : 2)
                || function.Clauses[0] is not
                {
                    Guard: null, Body: Expr.Case { Value: Expr.Variable examined, Clauses: { Count: >= 4 } branches }
                } row
                || row.Patterns[cursor] is not Erlang.Pattern.List
                { Items: [Erlang.Pattern.Variable current], Tail: Erlang.Pattern.Variable rest }
                || current.Name != examined.Name || branches[^1] is not
                {
                    Guard: null, Patterns: [var any], Body: Expr.Call
                    { Arguments: [var position, Expr.Tuple { Items: [var reason, Expr.Variable original] }] } reject
                }
                || !IsWildcard(any) || !HasOrdinaryClosedTryTarget(reject) || original.Name != current.Name
                || !TryFoldSourceConstant(position, out var line) || !TryFoldSourceConstant(reason, out var error)
                || branches.Select(arm => ReadFoldGuard(arm.Guard)).FirstOrDefault(test => test.HasValue)
                    is not { Access: { Name: var record, Arity: var width } })
            {
                return false;
            }

            var args = row.Patterns.Select((p, i) => i == cursor ? rest : p).OfType<Erlang.Pattern.Variable>().ToArray();
            if (args.Length != head || !DistinctBindings([.. args, current]))
            {
                return false;
            }

            Atom? enabled = null;
            Func<FunctionDefinition, Expr.Call, bool>? validEntry = null;
            Action? complete;
            if (marked)
            {
                if (function.Clauses[1].Patterns[4] is not Erlang.Pattern.Literal { Value: Atom yes }
                    || function.Clauses[2].Patterns[4] is not Erlang.Pattern.Literal { Value: Atom no }
                    || yes.Equals(no)
                    || ReadMarkedEnd(function.Clauses[1], true) is not { } first
                    || ReadMarkedEnd(function.Clauses[2], false) is not { } second)
                {
                    return false;
                }

                // The backedges below either forward the marker unchanged
                // or set it to the first terminal key.
                validEntry = (caller, call) => ReadTransferredFoldInput(caller, call, 4) is Expr.Literal literal
                    && (literal.Value.Equals(yes) || literal.Value.Equals(no));
                enabled = yes;
                complete = () =>
                {
                    int skip = Label();
                    owner.EmitAtomTest(4, yes.Name, skip);
                    first();
                    Mark(skip);
                    second();
                };
            }
            else if (function.Clauses[1] is
            {
                Guard: null, Patterns: [Erlang.Pattern.Variable result, var nil, Erlang.Pattern.Variable suffix],
                Body: Expr.RecordUpdate
                {
                    Value: Expr.Variable finishedState, Fields: [
                    {
                        Value: Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.Reverse, DynamicRemote: false
                        } finalReverse
                    } resultField]
                } update
            }
                && IsEmptyListPattern(nil) && DistinctBindings(result, suffix)
                && finishedState.Name == result.Name && update.Name == record && update.Arity == width
                && MatchesVariables(finalReverse.Arguments, suffix))
            {
                complete = () =>
                {
                    EmitFrameAllocation(3, 1);
                    SaveOutgoingX(0, 0);
                    owner.MoveToX0(XRegisterTag, 2);
                    EmitBranchCall(finalReverse, location);
                    EmitOwnedRecordHeap(width + 1, 1);
                    EmitFoldRecordSet(
                        width,
                        0,
                        0,
                        resultField.Index,
                        () => owner.EmitTypedRegister(0, ProperListTypeBits),
                        YRegisterTag
                    );
                    owner.EmitFrameReturn(1);
                };
            }
            else
            {
                return false;
            }

            var edges = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            var writers = new HashSet<int>();
            var atomFields = new HashSet<int>();
            var atoms = new SortedDictionary<Atom, Action<int>>(AtomDispatchOrder);
            var pairs = new SortedDictionary<Atom, Action<int>>(AtomDispatchOrder);
            var conversions = new SortedDictionary<Atom, Action>(AtomDispatchOrder);
            int required = 0;
            Atom? conversion = null;
            Action<int>? triple = null;
            Expr.RecordAccess? checkedRead = null;
            int invalid = 0;
            foreach (var branch in branches.SkipLast(1))
            {
                IReadOnlyList<Expr> parts = branch.Body is Expr.Sequence sequence ? sequence.Items : [branch.Body];
                if (parts is not [.., Expr.Call recur] || parts.Count > 2
                    || recur.Arguments.Count != function.Arity || recur.Function != function.Name
                    || !HasOrdinaryClosedTryTarget(recur) || !edges.Add(recur) || branch.Patterns.Count != 1)
                {
                    return false;
                }

                var bindings = new List<Erlang.Pattern.Variable>(args) { current };
                Atom key;
                bool single = branch.Patterns[0] is Erlang.Pattern.Literal;
                if (branch.Patterns[0] is Erlang.Pattern.Literal { Value: Atom symbol })
                {
                    key = symbol;
                }
                else if (branch.Patterns[0] is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom name }, ..] } tuple
                    && tuple.Items.Count is 2 or 3 && tuple.Items.Skip(1).All(x => x is Erlang.Pattern.Variable))
                {
                    key = name;
                    bindings.AddRange(tuple.Items.Skip(1).Cast<Erlang.Pattern.Variable>());
                }
                else
                {
                    return false;
                }

                int columns = bindings.Count - head - 1;
                Expr? bound = null;
                Erlang.Pattern.Variable? local = null;
                if (parts.Count == 2)
                {
                    if (parts[0] is not Expr.Match { Pattern: Erlang.Pattern.Variable variable, Value: var expression })
                    {
                        return false;
                    }

                    bindings.Add(variable);
                    local = variable;
                    bound = expression;
                }

                if (!DistinctBindings(bindings.ToArray()))
                {
                    return false;
                }

                bool Keeps(params int[] changed) => recur.Arguments.Select((argument, i) =>
                    changed.Contains(i) || argument is Expr.Variable kept && kept.Name == args[i].Name).All(x => x);
                if (ReadFoldGuard(branch.Guard) is { } guard)
                {
                    var write = bound ?? recur.Arguments[state];
                    if (!IsFoldField(
                        guard.Access,
                        args[state].Name,
                        record,
                        width
                    )
                        || write is not Expr.RecordUpdate { Value: Expr.Variable variable, Fields: var changes } fresh
                        || fresh.Name != record || fresh.Arity != width || variable.Name != args[state].Name
                        || changes.Count != Math.Max(1, columns) || changes.Any(change => !writers.Add(change.Index))
                        || local is not null && (recur.Arguments[state] is not Expr.Variable actual || actual.Name != local.Name)
                        || !Keeps(state, marked ? 4 : -1)
                        || marked && (recur.Arguments[4] is not Expr.Literal marker || !marker.Value.Equals(enabled)))
                    {
                        return false;
                    }

                    var check = guard.Access.Index;
                    if (single)
                    {
                        if (changes[0].Value is not Expr.Literal { Value: Atom literal } || changes[0].Index != check
                            || !atomFields.Add(check) || !atoms.TryAdd(
                                key,
                                miss =>
                            {
                                Test(miss, AtomTypeBits);
                                EmitOwnedRecordHeap(width + 1, marked ? 4 : head);
                                EmitFoldRecordSet(
                                    width,
                                    state,
                                    state,
                                    check,
                                    () => owner.LiteralOperand(literal)
                                );
                                Next();
                            }
                            ))
                        {
                            return false;
                        }
                    }
                    else
                    {
                        var indexes = new List<int>();
                        for (int i = 0; i < columns; i++)
                        {
                            string source = bindings[head + 1 + i].Name;
                            var candidates = changes.Where(change => change.Value is Expr.Variable v && v.Name == source).ToArray();
                            if (candidates.Length != 1)
                            {
                                return false;
                            }

                            indexes.Add(candidates[0].Index);
                        }

                        if (columns == 2)
                        {
                            if (!marked || triple is not null)
                            {
                                return false;
                            }

                            triple = miss =>
                            {
                                owner.EmitTuplePart(head, 0, temporary);
                                owner.EmitAtomTest(temporary, key.Name, miss);
                                Test(miss);
                                EmitOwnedRecordHeap(width + 1, head + 1);
                                owner.EmitTuplePart(head, 1, temporary);
                                owner.EmitTuplePart(head, 2, head);
                                EmitFoldRecordSet(
                                    width,
                                    state,
                                    state,
                                    indexes[0],
                                    () => owner.Operand(XRegisterTag, temporary),
                                    additional: (indexes[1], () => owner.Operand(XRegisterTag, head))
                                );
                                Next();
                            };
                        }
                        else if (!pairs.TryAdd(
                            key,
                            miss =>
                        {
                            Test(miss);
                            EmitOwnedRecordHeap(width + 1, payload + 1);
                            EmitFoldRecordSet(
                                width,
                                state,
                                state,
                                indexes[0],
                                () => owner.Operand(XRegisterTag, payload)
                            );
                            Next();
                        }
                        ))
                        {
                            return false;
                        }
                    }

                    void Test(int miss, int bits = 0)
                    {
                        owner.EmitTuplePart(state, check, temporary);
                        owner.EmitAtomTest(
                            temporary,
                            guard.Empty.Name,
                            miss,
                            bits
                        );
                    }

                    void Next()
                    {
                        if (enabled is not null)
                        {
                            owner.EmitConstant(enabled, 4);
                        }

                        EmitPreparedTail(recur, location);
                    }

                    continue;
                }

                if (single)
                {
                    return false;
                }

                var member = bindings[head + 1];
                if (marked && columns == 1 && local is null && branch.Guard is Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                        Left: Expr.Variable slot, Right: Expr.Literal { Value: Atom sentinel }
                    }
                    && slot.Name == args[1].Name && Keeps(1)
                    && recur.Arguments[1] is Expr.Variable chosen && chosen.Name == member.Name)
                {
                    if (!pairs.TryAdd(
                        key,
                        miss =>
                    {
                        owner.EmitAtomTest(1, sentinel.Name, miss);
                        owner.MoveRegister(
                            XRegisterTag,
                            payload,
                            XRegisterTag,
                            1
                        );
                        EmitPreparedTail(recur, location);
                    }
                    ))
                    {
                        return false;
                    }

                    continue;
                }

                if (!Keeps(2) || recur.Arguments[2] is not Expr.List
                    {
                        Items: [Expr.Variable appended], Tail: Expr.Variable list
                    } || list.Name != args[2].Name)
                {
                    return false;
                }

                if (!marked && columns == 2 && triple is null && branch.Guard is null
                    && bound is Expr.RecordConstruction { Wildcard: null } create
                    && appended.Name == local?.Name && RecordExpressions.Create(create).Items is
                        [Expr.Literal kind, Expr.Variable label, Expr.RecordAccess a, Expr.RecordAccess b]
                    && label.Name == member.Name && IsFoldField(
                        a,
                        bindings[head + 2].Name,
                        b.Name,
                        b.Arity
                    )
                    && IsFoldField(
                        b,
                        bindings[head + 2].Name,
                        a.Name,
                        a.Arity
                    ))
                {
                    checkedRead = a;
                    triple = miss =>
                    {
                        owner.EmitTuplePart(head, 0, tag);
                        owner.EmitAtomTest(tag, key.Name, miss);
                        owner.EmitTuplePart(head, 2, tag);
                        EmitDetailRecordTest(
                            tag,
                            a.Arity,
                            Term.A(a.Name),
                            invalid
                        );
                        EmitOwnedRecordHeap(5 + ConsHeapWords, tag + 1);
                        owner.EmitTuplePart(tag, a.Index, payload);
                        owner.EmitTuplePart(tag, b.Index, tag);
                        owner.EmitTuplePart(head, 1, head);
                        owner.EmitTupleHeader(XRegisterTag, 4, head);
                        owner.LiteralOperand(kind.Value);
                        owner.Operand(XRegisterTag, head);
                        owner.Operand(XRegisterTag, payload);
                        owner.Operand(XRegisterTag, tag);
                        AddItem(head, recur);
                    };

                    continue;
                }

                if (!marked || columns != 1 || conversion is not null && !conversion.Equals(key)
                    || branch.Guard is not Expr.Call
                    {
                        Function: AutoImportNames.IsRecord, Arguments: [
                            Expr.Variable inspected, Expr.Literal { Value: Atom inputTag }, Expr.Literal { Value: Integer count }]
                    } test
                    || inspected.Name != member.Name || !owner.ResolvesErlangBif(test)
                    || count.Value <= 1 || count.Value >= FirstReservedXRegister - head
                    || required != 0 && count.Value != required)
                {
                    return false;
                }

                required = (int)count.Value;
                conversion = key;
                if (bound is null && appended.Name == member.Name)
                {
                    if (!conversions.TryAdd(inputTag, () =>
                    {
                        EmitOwnedRecordHeap(ConsHeapWords, payload + 1);
                        AddItem(payload, recur);
                    }))
                    {
                        return false;
                    }
                }
                else if (bound is Expr.RecordConstruction { Wildcard: null } construction && appended.Name == local?.Name
                    && RecordExpressions.Create(construction).Items is [Expr.Literal target, ..] fields
                    && fields.Count == required && required - 1 <= payload - head + 1
                    && fields.Skip(1).Select((field, i) => field is Expr.RecordAccess access && access.Index == i + 1
                        && IsFoldField(
                            access,
                            member.Name,
                            inputTag.Name,
                            required
                        )).All(valid => valid))
                {
                    if (!conversions.TryAdd(
                        inputTag,
                        () =>
                    {
                        EmitOwnedRecordHeap(required + 1 + ConsHeapWords, payload + 1);
                        for (int i = 1; i < required; i++)
                        {
                            owner.EmitTuplePart(payload, i, head + i - 1);
                        }

                        owner.EmitTupleHeader(XRegisterTag, required, head);
                        owner.LiteralOperand(target.Value);
                        for (int i = 1; i < required; i++)
                        {
                            owner.Operand(XRegisterTag, head + i - 1);
                        }

                        AddItem(head, recur);
                    }
                    ))
                    {
                        return false;
                    }
                }
                else
                {
                    return false;
                }
            }

            if (conversion is not null && (conversions.Count < 2 || !pairs.TryAdd(
                conversion,
                miss =>
            {
                owner.EmitTupleCheck(payload, required, miss);
                owner.EmitTuplePart(payload, 0, tag);
                var labels = conversions.Keys.Reverse().ToDictionary(key => key, _ => Label());
                owner.EmitMembershipSelect(tag, miss, conversions.Keys.Select(key => ((Term)key, labels[key])));
                foreach (var (key, emit) in conversions.Reverse())
                {
                    Mark(labels[key]);
                    emit();
                }
            }
            )))
            {
                return false;
            }

            if (pairs.Count < 2 || atoms.Count == 0 || !HasFreshFoldEntries(
                function,
                state,
                record,
                width,
                edges,
                seed => atomFields.All(i => TryFoldSourceConstant(RecordExpressions.Create(seed).Items[i], out var value)
                    && value is Atom),
                validEntry
            ))
            {
                return false;
            }

            int rejected = Label();
            int scalar = Label();
            int end = Label();
            if (checkedRead is not null)
            {
                invalid = Label();
            }

            owner.EmitNonemptyList(cursor, end);
            owner.EmitListParts(
                cursor,
                XRegisterTag,
                head,
                XRegisterTag,
                cursor
            );
            if (triple is not null)
            {
                int three = Label();
                int two = Label();
                owner.EmitTupleArityDispatch(
                    rejected,
                    [(2, two), (3, three)],
                    head,
                    typeFailure: scalar
                );
                Mark(three);
                triple(rejected);
                Mark(two);
            }
            else
            {
                owner.Op(IsTuple, LabelTag, scalar);
                owner.Operand(XRegisterTag, head);
                owner.Op(TestArity, LabelTag, rejected);
                owner.Operand(XRegisterTag, head);
                owner.Operand(BeamWire.UnsignedTag, 2);
            }

            owner.EmitTuplePart(head, 0, tag);
            owner.EmitTuplePart(head, 1, payload);
            Dispatch(pairs, tag);
            Mark(scalar);
            Dispatch(atoms, head);
            Mark(rejected);
            EmitOwnedRecordHeap(3, head + 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(error);
            owner.Operand(XRegisterTag, head);
            owner.EmitConstant(line, 0);
            EmitPreparedTail(reject, location);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, cursor, failure);
            complete();
            if (checkedRead is not null)
            {
                var at = location;
                EmitAccessFailure(
                    invalid,
                    checkedRead,
                    XRegisterTag,
                    tag,
                    ref at
                );
            }

            return true;

            void AddItem(int source, Expr.Call next)
            {
                EmitBranchCons(() => owner.Operand(XRegisterTag, source), 2, 2);
                EmitPreparedTail(next, location);
            }

            void Dispatch(SortedDictionary<Atom, Action<int>> table, int register)
            {
                if (table.Count == 1)
                {
                    var (key, action) = table.Single();
                    owner.EmitAtomTest(register, key.Name, rejected);
                    action(rejected);

                    return;
                }

                var labels = table.Keys.Reverse().ToDictionary(key => key, _ => Label());
                owner.EmitMembershipSelect(register, rejected, table.Keys.Select(key => ((Term)key, labels[key])));
                foreach (var (key, action) in table.Reverse())
                {
                    Mark(labels[key]);
                    action(rejected);
                }
            }

            Action? ReadMarkedEnd(Clause clause, bool keep)
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [var empty, Erlang.Pattern.Variable id, Erlang.Pattern.Variable list,
                            Erlang.Pattern.Variable accumulator, _], Body: Expr.RecordConstruction { Wildcard: null } product
                    } || !DistinctBindings(id, list, accumulator) || !IsEmptyListPattern(empty))
                {
                    return null;
                }

                var tuple = RecordExpressions.Create(product);
                if (tuple.Items is not [.., Expr.Call
                    {
                        Module: ListModuleNames.Module,
                        Function: ListModuleNames.Reverse, DynamicRemote: false
                    } reverse]
                    || !MatchesVariables(reverse.Arguments, list))
                {
                    return null;
                }

                int slots = keep ? 2 : 1;
                var fields = new List<Action>();
                foreach (var part in tuple.Items.SkipLast(1))
                {
                    if (part is Expr.Variable member && member.Name == id.Name)
                    {
                        fields.Add(() => owner.Operand(YRegisterTag, slots - 1));
                    }
                    else if (keep && part is Expr.Variable variable && variable.Name == accumulator.Name)
                    {
                        fields.Add(() => owner.Operand(YRegisterTag, 0));
                    }
                    else if (TryFoldSourceConstant(part, out var constant))
                    {
                        fields.Add(() => owner.LiteralOperand(constant));
                    }
                    else
                    {
                        return null;
                    }
                }

                return () =>
                {
                    EmitFrameAllocation(2 + slots, slots);
                    if (keep)
                    {
                        SaveOutgoingX(state, 0);
                    }

                    SaveOutgoingX(1, slots - 1);
                    owner.MoveToX0(XRegisterTag, 2);
                    EmitBranchCall(reverse, location);
                    EmitOwnedRecordHeap(tuple.Items.Count + 1, 1);
                    owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count);
                    foreach (var emit in fields)
                    {
                        emit();
                    }

                    owner.Operand(XRegisterTag, 0);
                    owner.EmitFrameReturn(slots);
                };
            }
        }
    }
}
