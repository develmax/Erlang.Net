using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSingletonKeyLookup(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [{ Guard: null } row])
                return false;

            if (row is not
                {
                    Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.Variable key, ..],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call
                            {
                                Arguments: [
                        var id, Expr.Variable source]
                            } resolve
                        },
                    Expr.Case
                        {
                            Value: Expr.Call read, Clauses: [
                            {
                                Guard: var guard, Patterns: [Erlang.Pattern.List
                                {
                                    Items: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Variable repeated, ..]
                                    } tuple], Tail: null
                                }], Body: var accepted
                            }, ..,
                            { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: var rejected }]
                        } choice]
                    }
                }
                || !IndependentVariables(row.Patterns, bound) || row.Patterns.Any(IsWildcard) || IsWildcard(bound)
                || !IndependentVariables(tuple.Items.Skip(1),
                    [bound, .. row.Patterns.Cast<Erlang.Pattern.Variable>()])
                || !IndependentVariables([other], [bound, .. row.Patterns.Cast<Erlang.Pattern.Variable>()])
                || source.Name != context.Name || repeated.Name != key.Name || !MatchesVariables(read.Arguments, bound, key)
                || !TryFoldSourceConstant(id, out var selector) || !TryResolveOrdinaryCallTarget(resolve, out _)
                || !TryResolveOrdinaryCallTarget(read, out _))
                return TryEmitProjectedSingletonInsert(row, failure);

            if (row.Patterns is [_, _, Erlang.Pattern.Variable member] && tuple.Items is [_, Erlang.Pattern.Variable values]
                && !IsWildcard(values))
            {
                var branch = ReadMembershipChange(
                    choice,
                    bound,
                    key,
                    member,
                    values,
                    other
                );
                if (branch is null)
                    return false;

                int missing = Label();
                int invalid = branch.HasNil ? Label() : missing;
                var at = Start(
                    4,
                    2,
                    3,
                    1,
                    true
                );
                int scratch = branch.HasNil ? 2 : 0;
                EmitSingletonKeyCheck(
                    2,
                    3,
                    missing,
                    invalid,
                    scratch
                );
                SaveRequestField(1, 1, 0);
                if (guard is not null)
                {
                    owner.Op(IsList, LabelTag, invalid);
                    owner.Operand(YRegisterTag, 0);
                }

                branch.Emit(at, missing, invalid);

                return true;
            }

            if (function.Arity != 2 || choice.Clauses.Count != 2 || guard is not null || !TryFoldSourceConstant(rejected, out var absent))
                return false;

            if (accepted is Expr.Tuple { Items: [Expr.Literal { Value: Atom ok }, var result] })
            {
                var members = tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray();
                if (members.Length < 2 || members.Any(IsWildcard) || members.Length >= FirstReservedXRegister)
                    return false;

                Atom? tag = null;
                if (result is Expr.Variable forwarded && members.Length == 2 && forwarded.Name == members[1].Name)
                {
                    // One projected value is returned directly.
                }
                else if ((result is Expr.RecordConstruction record ? RecordExpressions.Create(record) : result)
                    is Expr.Tuple { Items: [Expr.Literal { Value: Atom name }, ..] } resultTuple
                    && MatchesVariables(resultTuple.Items.Skip(1).ToArray(), members))
                    tag = name;
                else
                    return false;

                int missing = Label();
                Start(
                    1,
                    0,
                    0,
                    null,
                    false
                );
                EmitSingletonKeyCheck(
                    members.Length,
                    0,
                    missing,
                    missing
                );
                EmitOwnedRecordHeap(3 + (tag is null ? 0 : members.Length + 2), 2);
                for (int i = 2; i < members.Length - 1; i++)
                    owner.EmitTuplePart(1, i, i);

                owner.EmitTuplePart(1, 1, 0);
                if (tag is not null)
                {
                    if (members.Length > 2)
                        owner.EmitTuplePart(1, members.Length - 1, 1);

                    owner.EmitTupleHeader(XRegisterTag, members.Length + 1);
                    owner.Operand(AtomTag, owner.Intern(tag.Name));
                    owner.Operand(YRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                    for (int i = 2; i < members.Length; i++)
                        owner.Operand(XRegisterTag, i == members.Length - 1 ? 1 : i);
                }

                owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(ok.Name)), (XRegisterTag, 0));
                owner.EmitFrameReturn(1);
                Missing(missing, 1);

                return true;
            }

            if (accepted is not Expr.Sequence { Items: [Expr.Call action, ..] } sequence
                || !MatchesVariables(action.Arguments, bound, key) || !TryResolveOrdinaryCallTarget(action, out _))
                return false;

            if (sequence.Items is [_, var constant] && TryFoldSourceConstant(constant, out var reply))
            {
                int missing = Label();
                var at = Start(
                    2,
                    1,
                    1,
                    0,
                    false
                );
                EmitSingletonKeyCheck(
                    tuple.Items.Count,
                    1,
                    missing,
                    missing
                );
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(2, 0);
                EmitBranchCall(action, at);
                owner.EmitConstant(reply, 0);
                owner.EmitFrameReturn(0);
                Missing(missing, 2);

                return true;
            }

            if (sequence.Items is not [_, Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable list]
                    }, Value: Expr.Call collect
                },
                    Expr.Call { Arguments: [Expr.Fun { SelfName: null } fun, Expr.Variable items] } apply]
                || !DistinctBindings(
                    context,
                    key,
                    bound,
                    list
                ) || !IndependentVariables(
                    tuple.Items.Skip(1),
                    context,
                    key,
                    bound,
                    list
                )
                || !MatchesVariables(collect.Arguments, context) || items.Name != list.Name || !TryResolveOrdinaryCallTarget(collect, out _)
                || !TryResolveOrdinaryCallTarget(apply, out _) || !HasClosedSettingResults(
                    collect,
                    success,
                    success,
                    true
                ))
                return false;

            var scope = tuple.Items.Skip(1).Cast<Erlang.Pattern.Variable>().Concat([context, key, bound, list])
                .Where(v => !IsWildcard(v)).ToDictionary(v => v.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            if (!ClosureCaptures.Capture(fun, scope).Keys.ToHashSet(StringComparer.Ordinal).SetEquals([context.Name, key.Name]))
                return false;

            int invalidResult = Label();
            var previous = Start(
                3,
                1,
                1,
                0,
                false
            );
            EmitSingletonKeyCheck(
                tuple.Items.Count,
                1,
                invalidResult,
                invalidResult
            );
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 2);
            previous = EmitBranchCall(action, previous);
            ReloadOutgoingY(1, 0);
            previous = EmitBranchCall(collect, previous);
            owner.EmitClosureAllocation(2, 1, 1);
            var old = variables;
            var priorOrder = entryCaptureOrder;
            entryCaptureOrder = new Dictionary<string, int>(StringComparer.Ordinal) { [context.Name] = 0, [key.Name] = 1 };
            variables = new(StringComparer.Ordinal) { [context.Name] = 1, [key.Name] = 0 };
            EmitGeneralClosure(fun, heapChecked: true, destination: 1);
            variables = old;
            entryCaptureOrder = priorOrder;
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitProtectedProjectionTail(apply, 2, previous);
            Missing(invalidResult, 3);

            return true;

            BeamSourceLocation Start(
                int slots,
                int first,
                int keySlot,
                int? lookupSlot,
                bool extra
            )
            {
                EmitFrameAllocation(function.Arity, slots);
                EmitFrameInitialization(0, first);
                if (extra)
                    SaveOutgoingX(2, 2);

                SaveOutgoingX(1, keySlot);
                if (slots == 3)
                    SaveOutgoingX(0, 2);

                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(selector, 0);
                var at = EmitBranchCall(resolve, location);
                if (lookupSlot is int slot)
                    SaveOutgoingX(0, slot);

                ReloadOutgoingY(keySlot, 1);

                return EmitBranchCall(read, at);
            }

            void Missing(int label, int slots)
            {
                Mark(label);
                owner.EmitConstant(absent, 0);
                owner.EmitFrameReturn(slots);
            }
        }

        private void EmitSingletonKeyCheck(
            int width,
            int key,
            int scalar,
            int invalid,
            int scratch = 0
        )
        {
            EmitSingletonTupleCheck(
                width,
                scalar,
                invalid,
                scratch
            );
            owner.EmitTuplePart(1, 0, scratch);
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.Operand(XRegisterTag, scratch);
            owner.Operand(YRegisterTag, key);
        }

        private sealed record MembershipChange(bool HasNil, Action<BeamSourceLocation, int, int> Emit);

        private MembershipChange? ReadMembershipChange(
            Expr.Case choice,
            Erlang.Pattern.Variable bound,
            Erlang.Pattern.Variable key,
            Erlang.Pattern.Variable member,
            Erlang.Pattern.Variable values,
            Erlang.Pattern.Variable other
        )
        {
            if (choice.Clauses[0].Body is not Expr.Case
                {
                    Value: Expr.Call
                    {
                        Module: ListModuleNames.Module, Function: ListModuleNames.Member, DynamicRemote: false
                    } lookup
                } test
                || !MatchesVariables(lookup.Arguments, member, values) || !ReadBooleanBranches(test, out var yes, out var no))
                return null;

            var guard = choice.Clauses[0].Guard;
            if (choice.Clauses is [_, { Guard: null, Patterns: [var nil], Body: var initial },
                { Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable result] } }]
                && guard is null && IsEmptyListPattern(nil) && !IsWildcard(other) && result.Name == other.Name
                && yes is Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                && ReadInsert(no, false) is { } add && ReadInsert(initial, true) is { } create)
            {
                return new(
                    true,
                    (at, missing, invalid) =>
                {
                    int insert = Label();
                    at = Check(at, insert);
                    owner.EmitFrameReturn(4);
                    Mark(insert);
                    Put(add, false, at);
                    Mark(missing);
                    EmitProjectionTest(IsNil, 0, invalid);
                    Put(create, true, at);
                    Mark(invalid);
                    EmitOwnedRecordHeap(3, 1);
                    owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(tag.Name)), (XRegisterTag, 0));
                    owner.EmitFrameReturn(4);
                }
                );
            }

            if (choice.Clauses.Count != 2 || !IsUnaryEntryTest(guard, AutoImportNames.IsList, values)
                || yes is not Expr.Sequence
                {
                    Items: [Expr.Call remove, Expr.Call
                    {
                        Arguments: [Expr.Variable target,
                    Expr.Tuple { Items: [Expr.Variable field, Expr.Call update] }]
                    } put, var complete]
                }
                || !MatchesVariables(remove.Arguments, bound, key) || target.Name != bound.Name || field.Name != key.Name
                || !MatchesVariables(update.Arguments, member, values)
                || !new[] { remove, update, put }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || !TryFoldSourceConstant(complete, out var done) || !TryFoldSourceConstant(no, out var absent)
                || !TryFoldSourceConstant(choice.Clauses[1].Body, out var bad))
                return null;

            return new(
                false,
                (at, _, invalid) =>
            {
                int skip = Label();
                at = Check(at, skip);
                ReloadOutgoingY(3, 1);
                ReloadOutgoingY(1, 0);
                at = EmitBranchCall(remove, at);
                ReloadOutgoingY(0, 1);
                ReloadOutgoingY(2, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    2
                );
                EmitRangeTrim(2, 2);
                at = EmitBranchCall(update, at);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTagMatchTuple(1, (YRegisterTag, 1), (XRegisterTag, 0));
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(2, 0);
                EmitBranchCall(put, at);
                owner.EmitConstant(done, 0);
                owner.EmitFrameReturn(0);
                Mark(skip);
                owner.EmitConstant(absent, 0);
                owner.EmitFrameReturn(4);
                Mark(invalid);
                owner.EmitConstant(bad, 0);
                owner.EmitFrameReturn(4);
            }
            );

            (Expr.Call Call, Term Reply)? ReadInsert(Expr body, bool empty)
            {
                if (body is not Expr.Sequence
                    {
                        Items: [Expr.Call
                        {
                            Arguments: [Expr.Variable receiver,
                        Expr.Tuple { Items: [Expr.Variable name, Expr.List { Items: [Expr.Variable head], Tail: var tail }] }]
                        } send, var response]
                    }
                    || receiver.Name != bound.Name || name.Name != key.Name || head.Name != member.Name
                    || !(empty ? tail is null : tail is Expr.Variable before && before.Name == values.Name)
                    || !TryResolveOrdinaryCallTarget(send, out _) || !TryFoldSourceConstant(response, out var reply))
                    return null;

                return (send, reply);
            }

            BeamSourceLocation Check(BeamSourceLocation at, int skip)
            {
                ReloadOutgoingY(0, 1);
                ReloadOutgoingY(2, 0);
                at = EmitBranchCall(lookup, at);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, skip);

                return at;
            }

            void Put((Expr.Call Call, Term Reply) step, bool empty, BeamSourceLocation at)
            {
                EmitOwnedRecordHeap(3 + ConsHeapWords, 0);
                if (empty)
                    EmitWindowSingleton(YRegisterTag, 2, 0);
                else
                {
                    owner.Op(PutList, YRegisterTag, 2);
                    owner.Operand(YRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                }

                owner.EmitTagMatchTuple(1, (YRegisterTag, 3), (XRegisterTag, 0));
                ReloadOutgoingY(1, 0);
                EmitRangeTrim(4, 0);
                EmitBranchCall(step.Call, at);
                owner.EmitConstant(step.Reply, 0);
                owner.EmitFrameReturn(0);
            }
        }

        private bool TryEmitProjectedSingletonInsert(Clause row, int failure)
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.Variable input, var shape], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable table, Value: Expr.Call
                            {
                                Arguments: [
                        var column, Expr.Variable source]
                            } resolve
                        },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable data, Value: Expr.Tuple
                            {
                                Items: [
                        Expr.Variable key, ..]
                            } record
                        },
                    Expr.Case
                        {
                            Value: Expr.Call probe, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.List
                                {
                                    Tail: null, Items: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Variable same, ..]
                                    } tuple]
                                }], Body: var conflict
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Sequence { Items: [Expr.Call insert, var ok] } }]
                        }]
                    }
                }
                || ReadEventRecord(shape) is not { Alias: { } whole, Fields.Count: 1 } entry
                || !entry.Fields.TryGetValue(key.Name, out int index) || !DistinctBindings(
                    input,
                    table,
                    whole,
                    data,
                    new Erlang.Pattern.Variable(key.Name)
                )
                || !IndependentVariables(
                    tuple.Items.Skip(1).ToArray(),
                    input,
                    whole,
                    table,
                    data,
                    new Erlang.Pattern.Variable(key.Name)
                )
                || !IndependentVariables(
                    [other],
                    input,
                    whole,
                    table,
                    data,
                    new Erlang.Pattern.Variable(key.Name)
                )
                || !record.Items.Skip(1).Any() || record.Items.Count >= FirstReservedXRegister || source.Name != input.Name
                || key.Name != same.Name || !MatchesVariables(probe.Arguments, table, same) || !MatchesVariables(insert.Arguments, table, data)
                || record.Items.Skip(1).Any(value => value is not Expr.RecordAccess { Value: Expr.Variable receiver } field
                    || receiver.Name != whole.Name || field.Name != entry.Tag.Name || field.Arity != entry.Count)
                || !new[] { resolve, probe, insert }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || !TryFoldSourceConstant(column, out var id) || !TryFoldSourceConstant(conflict, out var rejected)
                || !TryFoldSourceConstant(ok, out var success))
                return false;

            int add = Label();
            EmitDetailRecordTest(
                1,
                entry.Count,
                entry.Tag,
                failure
            );
            EmitFrameAllocation(2, 3);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(1, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(id, 0);
            var at = EmitBranchCall(resolve, location);
            EmitOwnedRecordHeap(record.Items.Count + 1, 1);
            owner.Op(GetTupleElement, YRegisterTag, 2);
            owner.Operand(BeamWire.UnsignedTag, index);
            owner.Operand(YRegisterTag, 1);
            for (int i = 1; i < record.Items.Count; i++)
                owner.EmitTuplePart(
                    2,
                    ((Expr.RecordAccess)record.Items[i]).Index,
                    i,
                    YRegisterTag
                );

            owner.EmitTupleHeader(YRegisterTag, record.Items.Count, 2);
            owner.Operand(YRegisterTag, 1);
            for (int i = 1; i < record.Items.Count; i++)
                owner.Operand(XRegisterTag, i);

            SaveOutgoingX(0, 0);
            ReloadOutgoingY(1, 1);
            at = EmitBranchCall(probe, at);
            EmitSingletonKeyCheck(
                tuple.Items.Count,
                1,
                add,
                add
            );
            owner.EmitConstant(rejected, 0);
            owner.EmitFrameReturn(3);
            Mark(add);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(3, 0);
            EmitBranchCall(insert, at);
            owner.EmitConstant(success, 0);
            owner.EmitFrameReturn(0);

            return true;
        }
    }
}
