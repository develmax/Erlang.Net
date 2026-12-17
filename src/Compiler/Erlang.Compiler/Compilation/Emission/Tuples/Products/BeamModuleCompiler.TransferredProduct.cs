using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private readonly HashSet<Expr.Call> copiedProductTransfers = new(ReferenceEqualityComparer.Instance);

    private sealed partial class GeneralEmitter
    {
        // beam_ssa_destructive_update: an incoming record is not unique
        // merely because it came from update_record. Every producer of both
        // levels must have emitted a copy and transferred it directly.
        private bool TryEmitTransferredProduct(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [var product, Erlang.Pattern.Variable tail], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable initial, Value: Expr.Call { Arguments.Count: 0 } create },
                    Expr.Match { Pattern: Erlang.Pattern.Variable packed, Value: Expr.Call convert },
                    Expr.Match { Pattern: Erlang.Pattern.Variable fresh, Value: Expr.Call { Arguments.Count: 0 } reset },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable outgoing, Erlang.Pattern.Variable updated] },
                            Value: Expr.Call combine
                        } check,
                    Expr.Call send,
                    Expr.Match { Pattern: Erlang.Pattern.Variable next, Value: Expr.RecordUpdate { Fields.Count: 2 } change },
                    Expr.Call { Arguments: [var first, var second, Expr.Variable returned, Expr.Variable suffix] } resume
                ]
                    }
                }]
                || ReadActionShape(product) is not
                {
                    Alias: { } state, Members:
                    [var a, var b, { Shape: Erlang.Pattern.Variable nested } c, { Shape: Erlang.Pattern.Variable original } d]
                } root
                || ReadActionShape(a.Shape) is not
                {
                    Alias: null, Members: [
                    { Shape: Erlang.Pattern.Variable receiver } left, { Shape: Erlang.Pattern.Variable handle } right]
                } pair
                || ReadActionShape(b.Shape) is not { Alias: null, Members: [{ Shape: Erlang.Pattern.Variable format } member] } basis
                || !DistinctBindings(
                    tail,
                    state,
                    receiver,
                    handle,
                    format,
                    nested,
                    original,
                    initial,
                    packed,
                    fresh,
                    outgoing,
                    updated,
                    next
                )
                || !MatchesVariables(convert.Arguments, [initial, format]) || !MatchesVariables(combine.Arguments, [packed, format, original])
                || !MatchesVariables(send.Arguments, [receiver, handle, outgoing]) || !root.Matches(change)
                || change.Fields.SingleOrDefault(field => field.Index == c.Index)?.Value is not Expr.RecordUpdate
                { Fields: [{ Value: Expr.Variable replacement } field] } edit
                || !IsEventUpdate(edit, nested) || replacement.Name != fresh.Name
                || change.Fields.SingleOrDefault(slot => slot.Index == d.Index)?.Value is not Expr.Variable applied
                || applied.Name != updated.Name || returned.Name != next.Name || suffix.Name != tail.Name
                || !TryFoldSourceConstant(first, out var x) || !TryFoldSourceConstant(second, out var y)
                || !BindActionCall(ref create) || !BindActionCall(ref convert) || !BindActionCall(ref reset)
                || !BindActionCall(ref combine) || !BindActionCall(ref send) || !BindActionCall(ref resume)
                || !HasOnlyLocalCalls(
                    function,
                    2,
                    (_, call) => owner.copiedProductTransfers.Contains(call)
                    && call.Arguments is [Expr.RecordUpdate prior, var extra]
                    && prior.Name == root.Tag.Name && prior.Arity == root.Width
                    && prior.Fields[0].Index == c.Index && prior.Fields[0].Value is Expr.RecordUpdate child
                    && child.Name == edit.Name && child.Arity == edit.Arity
                    && TryFoldSourceConstant(extra, out var value) && value is Nil
                ))
            {
                return false;
            }

            int bad = Label();
            owner.EmitTuplePart(0, a.Index, 2);
            pair.Check(this, 2, failure);
            owner.EmitTuplePart(0, b.Index, 3);
            basis.Check(this, 3, failure);
            EmitFrameAllocation(4, 4);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(3, 2);
            SaveOutgoingX(0, 3);
            var at = EmitBranchCall(create, location);
            EmitStackProjection(2, member.Index, 2);
            ReloadOutgoingY(2, 1);
            at = EmitBranchCall(convert, at);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(reset, at);
            owner.EmitTuplePart(
                3,
                d.Index,
                2,
                YRegisterTag
            );
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(2, 1);
            SaveOutgoingX(0, 2);
            owner.EmitSlotKills([0]);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            at = EmitBranchCall(combine, at);
            owner.EmitTupleCheck(0, 2, bad);
            owner.EmitTuplePart(0, 0, 2);
            EmitRangeProjection(0, 1, 0);
            owner.EmitTuplePart(
                1,
                left.Index,
                0,
                YRegisterTag
            );
            owner.EmitTuplePart(
                1,
                right.Index,
                1,
                YRegisterTag
            );
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 3);
            at = EmitBranchCall(send, at);
            EmitOwnedRecordHeap(root.Width + edit.Arity + 2, 0);
            owner.EmitTuplePart(
                2,
                c.Index,
                0,
                YRegisterTag
            );
            EmitOwnedRecordUpdate(
                edit.Arity,
                XRegisterTag,
                0,
                0,
                [(field.Index, YRegisterTag, 1, null)],
                unique: true
            );
            owner.Op(UpdateRecord, AtomTag, owner.Intern(UniqueRecordUpdateHint));
            owner.Operand(BeamWire.UnsignedTag, root.Width);
            owner.EmitTypedRegister(2, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(XRegisterTag, 2);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, c.Index + 1);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, d.Index + 1);
            owner.Operand(YRegisterTag, 0);
            owner.EmitConstant(y, 1);
            owner.EmitConstant(Nil.Value, 3);
            owner.EmitConstant(x, 0);
            EmitPreparedFrameTail(new EntryCall(
                resume,
                resume.Module,
                [],
                []
            ), at, 3);
            EmitTaggedCallMatchFailure(
                check,
                bad,
                at,
                at,
                true
            );

            return true;
        }
    }
}
