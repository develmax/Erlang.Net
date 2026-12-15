using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCheckedMapFold(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || !owner.CoreMapCallsEnabled
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable unchanged, var empty],
                    Body: Expr.Variable original
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable items, Erlang.Pattern.Variable keys],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable output, Erlang.Pattern.Variable rest] },
                            Value: Expr.Call
                            {
                                Module: ListModuleNames.Module, Function: ListModuleNames.MapFoldLeft or ListModuleNames.MapFoldRight,
                                DynamicRemote: false,
                                Arguments: [Expr.FunctionReference { Arity: 2 } callback, Expr.Call
                                {
                                    Module: MapModuleNames.Module, Function: MapModuleNames.FromList, DynamicRemote: false,
                                    Arguments: [Expr.Variable input]
                                } build, Expr.Variable list]
                            } fold
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Literal { Value: Integer expected },
                            Value: Expr.Call { Function: AutoImportNames.MapSize, Arguments: [Expr.Variable measured] } size
                        },
                        Expr.Variable returned
                    ]
                    }
                }] || !IsEmptyListPattern(empty) || IsWildcard(unchanged) || original.Name != unchanged.Name
                || !DistinctBindings(
                    items,
                    keys,
                    output,
                    rest
                )
                || input.Name != keys.Name || list.Name != items.Name || rest.Name != measured.Name || returned.Name != output.Name
                || !owner.ResolvesErlangBif(size) || !expected.Value.IsZero
                || !entries.TryGetValue((callback.Name, callback.Arity), out int entry)
                || !localFunctions.TryGetValue((callback.Name, callback.Arity), out var target)
                || owner.IsDeclaredNative((target.Name, target.Arity)))
            {
                return false;
            }

            bool knownList = HasOnlyLocalCalls(function, function.Arity, ReceivesProjectedList);
            bool knownMap = target.Clauses.Count > 0 && target.Clauses.All(row =>
                row.Body is Expr.Tuple
                {
                    Items: [_, Expr.Call
                    {
                        Module: MapModuleNames.Module, Function: MapModuleNames.Remove, DynamicRemote: false, Arguments.Count: 2
                    }]
                });
            int check = Label();
            int mismatch = Label();
            owner.Op(IsNil, LabelTag, check);
            if (knownList)
            {
                owner.EmitTypedRegister(1, ProperListTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 1);
            }

            owner.instructions.WriteByte(Return);
            Mark(check);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(0, 2, 1);
            SaveOutgoingX(0, 1);
            owner.EmitDeclaredFunctionReference(
                callback,
                entry,
                0,
                YRegisterTag
            );
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(build, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 0);
            at = EmitBranchCall(fold, at);

            // lists:mapfoldl/r always return a pair on success. The first
            // projection is dead on the failed assertion, so keep its carrier
            // live through map_size and project only on the successful edge.
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitCallLine(size, at);
            EmitMapCardinality(
                XRegisterTag,
                1,
                1,
                2,
                0,
                knownMap
            );
            TestMapCardinality(1, expected, mismatch);
            owner.EmitTuplePart(0, 0, 0);
            owner.EmitFrameReturn(0);
            Mark(mismatch);
            owner.Op(BadMatch, XRegisterTag, 1);

            return true;
        }

        private bool ReceivesProjectedList(FunctionDefinition caller, Expr.Call invocation)
        {
            if (invocation.Arguments[1] is not Expr.Variable input
                || caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, invocation)) is not { } clause)
            {
                return false;
            }

            // Each visited edge records which argument is known to carry
            // a list. A recursive edge by itself is not a base case.
            var visited = new HashSet<(string Name, int Arity, int Seed)>();
            bool concrete = false;
            foreach (var sequence in LocalFunctionEntries.Walk(clause.Body).OfType<Expr.Sequence>())
            {
                foreach (var item in sequence.Items)
                {
                    if (LocalFunctionEntries.Walk(item).Any(child => ReferenceEquals(child, invocation)))
                    {
                        break;
                    }

                    if (item is Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable bound] },
                            Value: Expr.Call call
                        } && bound.Name == input.Name && sequence.Items.Any(part => ReferenceEquals(part, invocation)
                            || part is Expr.Match match && ReferenceEquals(match.Value, invocation)))
                    {
                        return ProvePair(call, null) && concrete;
                    }
                }
            }

            return false;

            bool ProvePair(Expr expression, string? seed)
            {
                switch (expression)
                {
                    case Expr.Tuple { Items: [_, var output] }:
                        concrete = true;

                        return IsList(output, seed);
                    case Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable field] },
                            Value: Expr.Call producer
                        }, Expr.Tuple { Items: [_, Expr.Variable result] }]
                    }:
                        return !IsWildcard(field) && result.Name == field.Name && ProvePair(producer, seed);
                    case Expr.Case decision:
                        return decision.Clauses.Count > 0 && decision.Clauses.All(row => ProvePair(row.Body, seed));
                    case Expr.Call { Module: null, DynamicRemote: false } call:
                        var key = (call.Function, call.Arguments.Count);
                        if (!localFunctions.TryGetValue(key, out var target) || owner.IsDeclaredNative(key)
                            || target.IsInlineFailure || target.Clauses.Count == 0)
                        {
                            return false;
                        }

                        int slot = -1;
                        for (int index = call.Arguments.Count - 1; index >= 0; index--)
                        {
                            if (IsList(call.Arguments[index], seed))
                            {
                                slot = index;
                                break;
                            }
                        }
                        if (!visited.Add((call.Function, call.Arguments.Count, slot)))
                        {
                            return true;
                        }
                        foreach (var row in target.Clauses)
                        {
                            string? argument = slot >= 0 && row.Patterns[slot] is Erlang.Pattern.Variable variable
                                && !IsWildcard(variable) ? variable.Name : null;
                            if (!ProvePair(row.Body, argument))
                            {
                                return false;
                            }
                        }

                        return true;
                    default:
                        return false;
                }
            }

            static bool IsList(Expr value, string? seed) => value switch
            {
                Expr.Variable variable => variable.Name == seed,
                Expr.Literal { Value: Nil } => true,
                Expr.List list => list.Tail is null || IsList(list.Tail, seed),
                _ => false
            };
        }

        private void EmitMapCardinality(
            int tag,
            int register,
            int result,
            int live,
            int failure,
            bool proven
        )
        {
            owner.Op(GcBifOne, LabelTag, failure);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.MapSize, 1));
            if (proven)
                owner.EmitTypedRegister(register, MapTypeBits, registerTag: tag);
            else
                owner.Operand(tag, register);

            owner.Operand(XRegisterTag, result);
        }

        private void TestMapCardinality(int register, Integer expected, int failure)
        {
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.EmitTypedRegister(
                register,
                IntegerTypeBits,
                0,
                OtpSizeUpperBound
            );
            owner.LiteralOperand(expected);
        }

        private void EmitSingleRecordWrite(
            int width,
            int field,
            int sourceTag,
            int source,
            int destinationTag,
            int destination,
            string hint,
            Action write
        )
        {
            owner.Op(UpdateRecord, AtomTag, owner.Intern(hint));
            owner.Operand(BeamWire.UnsignedTag, width);
            owner.EmitTypedRegister(source, TupleTypeBits, registerTag: sourceTag);
            owner.Operand(destinationTag, destination);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, field + 1);
            write();
        }

        private bool TryEmitMapRemovalReply(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom kind },
                        Erlang.Pattern.Variable right, Erlang.Pattern.Literal check, Erlang.Pattern.Variable left, Erlang.Pattern.Variable payload]
                    },
                        var main], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable key, Value: Expr.Tuple pair },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable recipient, Value: Expr.Call
                                {
                                    Function: AutoImportNames.MapGet,
                                    Arguments: [Expr.Variable lookupKey, Expr.Variable table]
                                } lookup
                            },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable replacement, Value: Expr.Call
                                {
                                    DynamicRemote: false,
                                    Module: "maps", Function: "remove", Arguments: [Expr.Variable removed, Expr.Variable input]
                                } remove
                            },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable state, Value: Expr.RecordUpdate
                                {
                                    Value: Expr.Variable prior,
                                    Fields: [{ Value: Expr.Variable change } field]
                                } update
                            },
                            Expr.Call notify,
                            Expr.Case
                            {
                                Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.ExactEqual, Left: Expr.Call
                                    {
                                        Function: AutoImportNames.MapSize
                                    } size, Right: Expr.Literal { Value: Integer count }
                                }
                            } choice]
                        }
                },
                {
                    Patterns: [Erlang.Pattern.Literal { Value: Atom action }, var timed],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual, Left: Expr.Call
                        {
                            Function: AutoImportNames.MapSize, Arguments: [Expr.Variable probe]
                        } guard, Right: Expr.Literal { Value: Integer limit }
                    },
                    Body: Expr.Call { Arguments: [] } finish
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable unknown, var other], Body: Expr.Tuple
                    {
                        Items: [Expr.Literal fallback, Expr.Variable unchanged, Expr.Variable timeout]
                    }
                }]
                || ReadEventRecord(main) is not { Alias: { } alias } record || !record.Fields.TryGetValue(table.Name, out int index)
                || !DistinctBindings(
                    right,
                    left,
                    payload,
                    key,
                    recipient,
                    replacement,
                    state,
                    alias
                )
                || new[] { right, left, payload, key, recipient, replacement, state }.Any(variable => record.Fields.ContainsKey(variable.Name))
                || !MatchesVariables(pair.Items, left, right) || !owner.ResolvesErlangBif(lookup) || !owner.ResolvesErlangBif(size)
                || !owner.ResolvesErlangBif(guard) || !MatchesVariables(size.Arguments, replacement)
                || !MatchesVariables(notify.Arguments, recipient, payload) || !TryResolveOrdinaryCallTarget(notify, out _)
                || input.Name != table.Name || removed.Name != key.Name || lookupKey.Name != key.Name || field.Index != index
                || prior.Name != alias.Name || update.Name != record.Tag.Name || update.Arity != record.Count || change.Name != replacement.Name
                || !ReadBooleanBranches(choice, out var yes, out var no) || yes is not Expr.Tuple
                {
                    Items: [
                    Expr.Literal longTag, Expr.Variable full, Expr.RecordAccess { Value: Expr.Variable retained } read]
                }
                || no is not Expr.Tuple { Items: [Expr.Literal shortTag, Expr.Variable compact] }
                || full.Name != state.Name || retained.Name != state.Name || compact.Name != state.Name || read.Name != update.Name
                || read.Arity != record.Count || read.Index <= 0 || read.Index >= record.Count
                || ReadEventRecord(timed) is not { Alias: null } second || !MatchesType(second)
                || !second.Fields.TryGetValue(probe.Name, out int guarded) || !TryResolveOrdinaryCallTarget(finish, out _, allowControlTransfer: true)
                || ReadEventRecord(other) is not { Alias: { } last } third || !MatchesType(third) || unchanged.Name != last.Name
                || unknown.Name == last.Name || third.Fields.ContainsKey(unknown.Name) || !third.Fields.TryGetValue(timeout.Name, out int returned))
                return false;

            int valueOnly = Label();
            int atom = Label();
            int remaining = Label();
            EmitProjectionTest(IsTuple, 0, atom);
            EmitDetailRecordTest(
                0,
                5,
                kind,
                remaining,
                TupleTypeBits
            );
            owner.EmitTuplePart(0, 2, 2);
            // The reply payload is live into the success frame across the
            // removal call. Include it among the roots of the preceding pair.
            owner.frameEntryTupleReads.Add((entries[(function.Name, function.Arity)], 0, 4, 3));
            owner.EmitTuplePart(0, 4, 3);
            owner.Op(ExactEqualTest, LabelTag, remaining);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(check.Value);
            EmitDetailRecordTest(
                1,
                record.Count,
                record.Tag,
                failure
            );
            EmitOwnedRecordHeap(3, 4);
            owner.EmitTuplePart(1, index, 2);
            owner.EmitTuplePart(0, 1, 4);
            owner.EmitTuplePart(0, 3, 0);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, 4));
            owner.EmitCallLine(lookup, location);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.MapGet, 2));
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 4);
            EmitFrameAllocation(5, 3);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(1, 2);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(remove, CallLocation(lookup, location));
            EmitOwnedRecordHeap(record.Count + 1, 1);
            EmitSingleRecordWrite(
                record.Count,
                index,
                YRegisterTag,
                2,
                YRegisterTag,
                2,
                record.Count < RecordUpdateArityLimit ? ReuseRecordUpdateHint : RecordCopyHint,
                () => owner.EmitTypedRegister(0, MapTypeBits)
            );
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            SaveOutgoingX(0, 1);
            ClearDetailSlots(0);
            owner.MoveToX0(XRegisterTag, 2);
            at = EmitBranchCall(notify, at);
            owner.EmitCallLine(size, at);
            EmitMapCardinality(
                YRegisterTag,
                1,
                0,
                0,
                0,
                true
            );
            TestMapCardinality(0, count, valueOnly);
            EmitOwnedRecordHeap(4, 0);
            EmitSavedRecordField(2, read.Index, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(longTag.Value);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(3);
            Mark(valueOnly);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(shortTag.Value);
            owner.Operand(YRegisterTag, 2);
            owner.EmitFrameReturn(3);
            Mark(atom);
            owner.EmitAtomTest(0, action.Name, remaining);
            EmitDetailRecordTest(
                1,
                record.Count,
                record.Tag,
                failure
            );
            owner.EmitTuplePart(1, guarded, 2);
            EmitMapCardinality(
                XRegisterTag,
                2,
                2,
                3,
                remaining,
                false
            );
            TestMapCardinality(2, limit, remaining);
            EmitPreparedTail(finish, location);
            Mark(remaining);
            EmitDetailRecordTest(
                1,
                record.Count,
                record.Tag,
                failure
            );
            EmitOwnedRecordHeap(4, 2);
            owner.EmitTuplePart(1, returned, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(fallback.Value);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);

            return true;

            bool MatchesType(EventRecord another) => another.Count == record.Count && another.Tag.Equals(record.Tag);
        }
    }
}
