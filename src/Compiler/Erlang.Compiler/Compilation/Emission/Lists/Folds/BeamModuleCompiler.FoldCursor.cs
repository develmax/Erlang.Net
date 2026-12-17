using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record FoldCursorPlan(
            string Record,
            int Width,
            HashSet<Expr.Call> Edges,
            Expr.Call? InnerCall,
            bool PassThrough,
            Func<Expr.RecordConstruction, bool>? AcceptSeed,
            Action<int> Emit
        );

        // A nested cursor can borrow the accumulator only when the caller
        // replaces the projected field after the call and does not preserve
        // an alias. Recheck both the seed and the complete set of backedges.
        private bool TryEmitFoldCursor(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || ReadFoldCursor(function, true) is not { } plan)
            {
                return false;
            }

            bool Fresh(FunctionDefinition entry, FoldCursorPlan body) =>
                HasFreshFoldEntries(
                    entry,
                    1,
                    body.Record,
                    body.Width,
                    body.Edges,
                    body.AcceptSeed
                );

            if (!Fresh(function, plan))
            {
                bool seen = false;
                if (!plan.PassThrough || !CanUseEntryTypeFacts() || owner.IsDeclaredNative((function.Name, function.Arity))
                    || !HasOnlyLocalCalls(
                        function,
                        2,
                        (caller, call) =>
                    {
                        if (caller.Name == function.Name && caller.Arity == 2)
                        {
                            return plan.Edges.Contains(call);
                        }

                        seen = true;

                        return ReadFoldCursor(caller, true) is { } parent
                            && ReferenceEquals(parent.InnerCall, call) && Fresh(caller, parent);
                    }
                    ) || !seen)
                {
                    return false;
                }
            }

            plan.Emit(failure);

            return true;
        }

        private FoldCursorPlan? ReadFoldCursor(FunctionDefinition function, bool nestedAllowed)
        {
            if (function.Arity != 2 || function.Clauses.Count is not (2 or 3)
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [var input, Erlang.Pattern.Variable state],
                    Body: Expr.Case { Value: Expr.Variable selector, Clauses: { Count: >= 2 } arms } choice
                }
                || arms.Select(row => ReadFoldGuard(row.Guard)).FirstOrDefault(g => g.HasValue)
                    is not { Access: { Name: var record, Arity: var width } }
                || function.Clauses[^1] is not { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable terminal] } last
                || !IsEmptyListPattern(nil))
            {
                return null;
            }

            var variables = new List<Erlang.Pattern.Variable> { state };
            Action? reject = null;
            if (input is AliasPattern alias)
            {
                if (!TryReadPatternAlias(alias, out var whole, out input)
                    || arms[^1] is not
                    {
                        Guard: null, Patterns: [var wildcard],
                        Body: Expr.Call
                        {
                            Arguments: [var position, Expr.Tuple
                            { Items: [var reason, Expr.List { Tail: null } details] }]
                        } exit
                    }
                    || !IsWildcard(wildcard) || !TryFoldSourceConstant(position, out var line)
                    || !TryFoldSourceConstant(reason, out var message) || !MatchesVariables(details.Items, whole, state)
                    || !HasOrdinaryClosedTryTarget(exit) || !NeverReturns(exit, []))
                {
                    return null;
                }

                variables.Add(whole);
                reject = () =>
                {
                    EmitOwnedRecordHeap(2 * ConsHeapWords + 3, 2);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
                    owner.EmitTupleHeader(XRegisterTag, 2, 1);
                    owner.LiteralOperand(message);
                    owner.Operand(XRegisterTag, 0);
                    owner.EmitConstant(line, 0);
                    EmitPreparedTail(exit, location);
                };
            }

            if (input is not Erlang.Pattern.List
                {
                    Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value] }],
                    Tail: Erlang.Pattern.Variable tail
                } || key.Name != selector.Name || !DistinctBindings([.. variables, key, value, tail]))
            {
                return null;
            }

            variables.AddRange([key, value, tail]);
            var edges = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            var columns = new HashSet<int>();
            var groups = new SortedDictionary<Atom, Action<int>>(AtomDispatchOrder);
            Expr.Call? innerCall = null;
            Expr.RecordAccess? innerAccess = null;
            Expr.RecordConstruction? innerSeed = null;
            Func<Expr.RecordConstruction, bool>? accepts = null;
            foreach (var row in arms.SkipLast(reject is null ? 0 : 1))
            {
                IReadOnlyList<Expr> items = row.Body is Expr.Sequence sequence ? sequence.Items : [row.Body];
                if (row.Patterns is not [Erlang.Pattern.Literal { Value: Atom name }] || groups.ContainsKey(name)
                    || items is not [.., Expr.Call { Arguments: [Expr.Variable next, var argument] } recur]
                    || next.Name != tail.Name || recur.Function != function.Name
                    || !HasOrdinaryClosedTryTarget(recur) || !edges.Add(recur))
                {
                    return null;
                }

                int prefix = items.Count - 1;
                List<Erlang.Pattern.Variable> locals = [.. variables];
                if (argument is Expr.Variable bound && prefix > 0 && items[prefix - 1] is Expr.Match
                    { Pattern: Erlang.Pattern.Variable destination, Value: var expression } && destination.Name == bound.Name)
                {
                    locals.Add(destination);
                    argument = expression;
                    prefix--;
                }

                if (argument is not Expr.RecordUpdate { Value: Expr.Variable source, Fields: [var field] } write
                    || source.Name != state.Name || write.Name != record || write.Arity != width || !columns.Add(field.Index))
                {
                    return null;
                }

                if (prefix == 0 && ReadFoldGuard(row.Guard) is { } guard && IsFoldField(
                    guard.Access,
                    state.Name,
                    record,
                    width
                )
                    && guard.Access.Index == field.Index && field.Value is Expr.Variable v && v.Name == value.Name)
                {
                    groups.Add(
                        name,
                        miss =>
                    {
                        owner.EmitTuplePart(1, field.Index, 4);
                        owner.EmitAtomTest(4, guard.Empty.Name, miss);
                        EmitOwnedRecordHeap(width + 1, 4);
                        EmitFoldRecordSet(
                            width,
                            1,
                            1,
                            field.Index,
                            () => owner.Operand(XRegisterTag, 2)
                        );
                        owner.MoveToX0(XRegisterTag, 3);
                        EmitPreparedTail(recur, location);
                    }
                    );
                }
                else if (prefix == 1 && row.Guard is null && items[0] is Expr.Match
                { Pattern: Erlang.Pattern.Variable previous, Value: Expr.RecordAccess read }
                    && IsFoldField(
                        read,
                        state.Name,
                        record,
                        width
                    ) && read.Index == field.Index
                    && field.Value is Expr.List { Items: [Expr.Variable first], Tail: Expr.Variable rest }
                    && first.Name == value.Name && previous.Name == rest.Name)
                {
                    locals.Add(previous);
                    groups.Add(
                        name,
                        _ =>
                    {
                        EmitOwnedRecordHeap(width + 1 + ConsHeapWords, 4);
                        owner.EmitTuplePart(1, field.Index, 0);
                        EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 0, 0);
                        EmitFoldRecordSet(
                            width,
                            1,
                            1,
                            field.Index,
                            () => owner.EmitTypedRegister(0, ConsTypeBits)
                        );
                        owner.MoveToX0(XRegisterTag, 3);
                        EmitPreparedTail(recur, location);
                    }
                    );
                }
                else if (nestedAllowed && innerCall is null && prefix == 2 && row.Guard is null
                    && items[0] is Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable selected, Value: Expr.Case
                        {
                            Value: Expr.RecordAccess old, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom empty }],
                                Body: Expr.RecordConstruction { Wildcard: null } seed
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable existing], Body: Expr.Variable keep }]
                        }
                    }
                    && IsFoldField(
                        old,
                        state.Name,
                        record,
                        width
                    ) && old.Index == field.Index && existing.Name == keep.Name
                    && items[1] is Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call child }
                    && field.Value is Expr.Variable fresh && fresh.Name == result.Name
                    && MatchesVariables(child.Arguments, value, selected) && child.Function != function.Name
                    && HasOrdinaryClosedTryTarget(child) && localFunctions.TryGetValue((child.Function, 2), out var target)
                    && !owner.IsDeclaredNative((child.Function, 2))
                    && ReadFoldCursor(target, false) is { PassThrough: true } sub
                    && sub.Record == seed.Definition.Name && sub.Width == seed.Definition.Fields.Count + 1)
                {
                    locals.AddRange([existing, selected, result]);
                    var constants = new List<Term>();
                    foreach (var part in RecordExpressions.Create(seed).Items)
                    {
                        if (!TryFoldSourceConstant(part, out var term))
                        {
                            return null;
                        }

                        constants.Add(term);
                    }

                    innerCall = child;
                    innerSeed = seed;
                    innerAccess = old;
                    accepts = initial => TryFoldSourceConstant(RecordExpressions.Create(initial).Items[field.Index], out var t)
                        && t.Equals(empty);
                    groups.Add(
                        name,
                        _ =>
                    {
                        int reuse = Label();
                        int join = Label();
                        EmitFrameAllocation(4, 2);
                        SaveOutgoingX(3, 0);
                        SaveOutgoingX(1, 1);
                        owner.EmitTuplePart(1, field.Index, 0);
                        owner.EmitAtomTest(
                            0,
                            empty.Name,
                            reuse,
                            AtomTypeBits | TupleTypeBits
                        );
                        EmitOwnedRecordHeap(sub.Width + 1, 3);
                        owner.EmitTupleHeader(XRegisterTag, sub.Width, 1);
                        foreach (var term in constants)
                        {
                            owner.LiteralOperand(term);
                        }

                        JumpTo(join);
                        Mark(reuse);
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            1
                        );
                        Mark(join);
                        owner.MoveToX0(XRegisterTag, 2);
                        var at = EmitBranchCall(child, location);
                        EmitOwnedRecordHeap(width + 1, 1);
                        EmitFoldRecordSet(
                            width,
                            1,
                            1,
                            field.Index,
                            () => owner.EmitTypedRegister(0, TupleTypeBits),
                            YRegisterTag
                        );
                        ReloadOutgoingY(0, 0);
                        EmitProtectedProjectionTail(recur, 2, at);
                    }
                    );
                }
                else
                {
                    return null;
                }

                if (!DistinctBindings(locals.ToArray()))
                {
                    return null;
                }
            }

            bool pass = last.Body is Expr.Variable identity && identity.Name == terminal.Name && !IsWildcard(terminal);
            Action? finish = null;
            if (innerAccess is { } outer && innerSeed is { } init)
            {
                if (!pass || function.Clauses.Count != 3 || function.Clauses[1] is not
                    {
                        Guard: Expr.Call
                        {
                            Function: AutoImportNames.IsRecord, Arguments: [
                            Expr.RecordAccess test, Expr.Literal { Value: Atom childTag }, Expr.Literal { Value: Integer size }]
                        } guard,
                        Patterns: [var end, Erlang.Pattern.Variable accumulator],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable inner, Value: Expr.RecordAccess extract },
                            Expr.Match { Pattern: Erlang.Pattern.Variable list, Value: Expr.RecordAccess member },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable result, Value: Expr.RecordUpdate
                                { Value: Expr.Variable from, Fields: [{ Value: Expr.Call reverse } field] } rewrite
                            },
                            Expr.RecordUpdate { Value: Expr.Variable baseValue, Fields: [{ Value: Expr.Variable updated } replace] } set]
                        }
                    }
                    || !IsEmptyListPattern(end) || !owner.ResolvesErlangBif(guard) || childTag.Name != init.Definition.Name
                    || size.Value != init.Definition.Fields.Count + 1 || !DistinctBindings(
                        accumulator,
                        inner,
                        list,
                        result
                    )
                    || !IsFoldField(
                        test,
                        accumulator.Name,
                        record,
                        width
                    ) || !IsFoldField(
                        extract,
                        accumulator.Name,
                        record,
                        width
                    )
                    || test.Index != outer.Index || extract.Index != outer.Index || replace.Index != outer.Index
                    || set.Name != record || set.Arity != width || baseValue.Name != accumulator.Name || updated.Name != result.Name
                    || !IsFoldField(
                        member,
                        inner.Name,
                        childTag.Name,
                        (int)size.Value
                    )
                    || rewrite.Name != childTag.Name || rewrite.Arity != member.Arity || field.Index != member.Index
                    || from.Name != inner.Name || !Reverses(reverse, list))
                {
                    return null;
                }

                finish = () =>
                {
                    int skip = Label();
                    owner.EmitTuplePart(1, outer.Index, 0);
                    owner.Op(IsTuple, LabelTag, skip);
                    owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
                    EmitFrameAllocation(2, 2);
                    SaveOutgoingX(0, 0);
                    SaveOutgoingX(1, 1);
                    owner.EmitTuplePart(0, field.Index, 0);
                    EmitBranchCall(reverse, location);
                    EmitOwnedRecordHeap(width + member.Arity + 2, 1);
                    EmitFoldRecordSet(
                        member.Arity,
                        0,
                        0,
                        field.Index,
                        () => owner.EmitTypedRegister(0, ProperListTypeBits),
                        YRegisterTag
                    );
                    EmitFoldRecordSet(
                        width,
                        1,
                        0,
                        outer.Index,
                        () => owner.EmitTypedRegister(0, TupleTypeBits),
                        YRegisterTag
                    );
                    owner.EmitFrameReturn(2);
                    Mark(skip);
                };
            }
            else if (function.Clauses.Count != 2)
            {
                return null;
            }
            else if (!pass)
            {
                if (last.Body is not Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable list, Value: Expr.RecordAccess member },
                        Expr.RecordUpdate { Value: Expr.Variable source, Fields: [{ Value: Expr.Call reverse } field] } rewrite]
                    }
                    || !DistinctBindings(list, terminal) || !IsFoldField(
                        member,
                        terminal.Name,
                        record,
                        width
                    )
                    || rewrite.Name != record || rewrite.Arity != width || field.Index != member.Index
                    || source.Name != terminal.Name || !Reverses(reverse, list))
                {
                    return null;
                }

                finish = () =>
                {
                    EmitFrameAllocation(2, 1);
                    SaveOutgoingX(1, 0);
                    owner.EmitTuplePart(1, field.Index, 0);
                    EmitBranchCall(reverse, location);
                    EmitOwnedRecordHeap(width + 1, 1);
                    EmitFoldRecordSet(
                        width,
                        0,
                        0,
                        field.Index,
                        () => owner.EmitTypedRegister(0, ProperListTypeBits),
                        YRegisterTag
                    );
                    owner.EmitFrameReturn(1);
                };
            }

            if (groups.Count < 2)
            {
                return null;
            }

            return new FoldCursorPlan(
                record,
                width,
                edges,
                innerCall,
                pass && finish is null,
                accepts,
                failure =>
            {
                int end = Label();
                int miss = Label();
                int selectorRegister = reject is null ? 0 : 4;
                owner.EmitNonemptyList(0, end);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    3
                );
                owner.EmitTupleCheck(2, 2, failure);
                owner.EmitTuplePart(2, 0, selectorRegister);
                owner.EmitTuplePart(2, 1, 2);
                var labels = groups.Keys.Reverse().ToDictionary(name => name, _ => Label());
                owner.EmitMembershipSelect(selectorRegister, miss, groups.Keys.Select(name => ((Term)name, labels[name])));
                foreach (var (name, emit) in groups.Reverse())
                {
                    Mark(labels[name]);
                    emit(miss);
                }

                if (reject is not null)
                {
                    Mark(miss);
                    reject();
                }

                Mark(end);
                owner.EmitNilTest(XRegisterTag, 0, failure);
                finish?.Invoke();
                if (pass)
                {
                    owner.MoveToX0(XRegisterTag, 1);
                    owner.instructions.WriteByte(Return);
                }

                if (reject is null)
                {
                    EmitBinaryCaseFailure(choice, miss, selectorRegister);
                }
            }
            );

            bool Reverses(Expr.Call reverse, Erlang.Pattern.Variable list) =>
                reverse is { Module: ListModuleNames.Module, Function: ListModuleNames.Reverse, DynamicRemote: false }
                && MatchesVariables(reverse.Arguments, list);
        }
    }
}
