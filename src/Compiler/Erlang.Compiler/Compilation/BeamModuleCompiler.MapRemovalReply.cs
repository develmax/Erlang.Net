using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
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
