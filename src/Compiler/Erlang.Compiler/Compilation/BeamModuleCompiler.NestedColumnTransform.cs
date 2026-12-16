using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private void EmitSavedColumnMap(
            Term key,
            int source,
            int slot,
            int failure
        )
        {
            EmitMapTest(source, failure);
            EmitMapInstruction(
                false,
                0,
                source,
                source + 1,
                1,
                source
            );
            owner.LiteralOperand(key);
            owner.Operand(YRegisterTag, slot);
        }

        // Two successive products consume fields from the same immutable input.
        // Preserve the checked carriers rather than materializing their children
        // before calls. Only the first projection of the middle pair is live.
        private bool PlanNestedColumnTransform(
            CursorFlow flow,
            CursorBlock entry,
            Clause row,
            CursorBlock miss
        )
        {
            if (row.Patterns is not [Erlang.Pattern.Literal { Value: Atom }, var message, var input]
                || ReadActionShape(message) is not
                { Alias: null, Members: [{ Shape: Erlang.Pattern.Variable item } payload] } request
                || ReadActionShape(input) is not
                {
                    Alias: { } root, Members: [var origin, { Shape: Erlang.Pattern.Variable context } environment,
                    { Shape: Erlang.Pattern.Variable options } config, var ownerField, { Shape: Erlang.Pattern.Variable table } column,
                        var prior, { Shape: Erlang.Pattern.Variable previous } last]
                } state
                || ReadActionShape(origin.Shape) is not
                {
                    Alias: null, Members: [{ Shape: Erlang.Pattern.Variable left } first,
                    { Shape: Erlang.Pattern.Variable right } second]
                } initial
                || ReadActionShape(ownerField.Shape) is not
                {
                    Alias: { } held, Members: [{ Shape: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable flag, var ignored] } } pair,
                    { Shape: Erlang.Pattern.Variable basis } source]
                } part
                || !IsWildcard(ignored)
                || ReadActionShape(prior.Shape) is not { Alias: null, Members: [{ Shape: Erlang.Pattern.Variable key } lookup] } saved
                || row.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable token, Value: Expr.Call acquire },
                        Expr.Match { Pattern: Erlang.Pattern.Variable product, Value: Expr.Call construct },
                        Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.RecordAccess { Value: Expr.Variable receiver } access },
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable prepared,
                        Value: Expr.Call { Arguments: [Expr.RecordUpdate { Fields: [var change] } update] } prepare
                    },
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable returned, Erlang.Pattern.Variable extra] },
                        Value: Expr.Call deliver
                    } match,
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable changed,
                        Value: Expr.RecordUpdate { Fields: [var a, var b] } finish
                    },
                        Expr.Call { Arguments: [var selector, var marker, Expr.Variable result, Expr.Variable suffix] } tail
                    ]
                }
                || !DistinctBindings(
                    root,
                    item,
                    context,
                    options,
                    table,
                    previous,
                    left,
                    right,
                    held,
                    flag,
                    basis,
                    key,
                    token,
                    product,
                    value,
                    prepared,
                    returned,
                    extra,
                    changed
                )
                || !MatchesVariables(acquire.Arguments, [options]) || !BindActionCall(ref acquire)
                || !MatchesVariables(construct.Arguments, [left, right, item, previous, options, key, flag, token]) || !BindActionCall(ref construct)
                || receiver.Name != product.Name || access.Index <= 0 || access.Index >= access.Arity
                || !state.Matches(update) || change.Index != ownerField.Index
                || change.Value is not Expr.RecordUpdate { Fields: [{ Value: Expr.Call { Arguments.Count: 0 } fresh } reset, var patch] } inner
                || !part.Matches(inner) || patch.Index != source.Index
                || ReadActionMap(patch.Value, basis, token.Name) is not { } firstMap
                || !BindActionCall(ref fresh) || !BindActionCall(ref prepare)
                || !MatchesVariables(deliver.Arguments, [product, prepared]) || !BindActionCall(ref deliver)
                || !state.Matches(finish, returned) || a.Index != environment.Index || b.Index != column.Index
                || a.Value is not Expr.RecordUpdate { Fields: [{ Value: Expr.Variable copy } field] } edit
                || !IsEventUpdate(edit, context) || copy.Name != value.Name
                || ReadActionMap(b.Value, table, item.Name) is not { } secondMap
                || ReadCheckedEventConstant(selector) is not { } prefix || ReadCheckedEventConstant(marker) is not { } constant
                || result.Name != changed.Name || suffix.Name != extra.Name || !BindActionCall(ref tail))
            {
                return false;
            }

            const int frame = 7;
            var badState = ActionFailure(flow, finish, 3);
            var badContext = ActionFailure(flow, edit, 1);
            var badResult = ActionFailure(flow, match);
            var badProduct = ActionFailure(
                flow,
                0,
                access.SourceLine,
                access.PreprocessorFile
            );
            // Non-returning map errors keep the original frame operand across beam_trim.
            var badPatch = ActionMapError(firstMap.Change, 1, frame);
            var badTable = ActionMapError(secondMap.Change, 2, frame);
            flow.Place(badTable);
            flow.Place(badPatch);
            entry.Emit = () =>
            {
                owner.EmitTuplePart(1, 0, 3);
                owner.EmitTuplePart(1, payload.Index, 4);
                owner.EmitAtomTest(3, request.Tag.Name, miss.Label);
                state.Check(this, 2, miss.Label);
                owner.EmitTuplePart(2, origin.Index, 3);
                initial.Check(this, 3, miss.Label);
                owner.EmitTuplePart(2, ownerField.Index, 5);
                part.Check(this, 5, miss.Label);
                owner.EmitTuplePart(5, pair.Index, 6);
                EmitTupleArityGuard(6, 2, miss.Label);
                owner.EmitTuplePart(2, prior.Index, 7);
                saved.Check(this, 7, miss.Label);

                EmitFrameAllocation(8, frame);
                SaveOutgoingX(6, 1);
                SaveOutgoingX(3, 2);
                SaveOutgoingX(5, 3);
                SaveOutgoingX(7, 4);
                SaveOutgoingX(4, 5);
                SaveOutgoingX(2, 6);
                SaveRequestField(2, config.Index, 0);
                ReloadOutgoingY(0, 0);
                var at = EmitBranchCall(acquire, owner.lastEmittedLine);
                EmitSavedRecordField(4, lookup.Index, 5);
                EmitSavedRecordField(1, 0, 6);
                EmitSavedRecordField(2, first.Index, 1);
                EmitSavedRecordField(2, second.Index, 2);
                EmitSavedRecordField(6, last.Index, 3);
                ReloadOutgoingY(5, 7);
                SaveOutgoingX(0, 4);
                owner.EmitOrderedTailMoves([(0, 1), (1, 2), (2, 7), (7, 0)], [], [(4, 0)]);
                ClearDetailSlots(2);
                EmitRangeTrim(2, frame - 2);
                at = EmitBranchCall(construct, at);

                SaveOutgoingX(0, 0);
                EmitDetailRecordTest(
                    0,
                    access.Arity,
                    Term.A(access.Name),
                    badProduct.Label
                );
                at = EmitBranchCall(fresh, at);
                EmitSavedRecordField(1, source.Index, 1);
                EmitSavedColumnMap(
                    firstMap.Key,
                    1,
                    2,
                    badPatch.Label
                );
                EmitOwnedRecordHeap(part.Width + state.Width + 2, 2);
                EmitActionColumns(
                    inner,
                    YRegisterTag,
                    1,
                    0,
                    (reset.Index, XRegisterTag, 0, 0),
                    (patch.Index, XRegisterTag, 1, MapTypeBits)
                );
                EmitStackRecordUpdateTo(
                    state.Width,
                    4,
                    0,
                    true,
                    (ownerField.Index, XRegisterTag, 0, TupleTypeBits)
                );
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    2
                );
                EmitRangeTrim(2, frame - 4);
                at = EmitBranchCall(prepare, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                at = EmitBranchCall(deliver, at);

                EmitTupleArityGuard(0, 2, badResult.Label);
                EmitSavedRecordField(2, environment.Index, 1);
                EmitDetailRecordTest(
                    1,
                    edit.Arity,
                    Term.A(edit.Name),
                    badContext.Label
                );
                EmitOwnedRecordHeap(edit.Arity + 1, 2);
                EmitSavedRecordField(0, access.Index, 2);
                EmitOwnedRecordUpdate(
                    edit.Arity,
                    XRegisterTag,
                    1,
                    1,
                    [(field.Index, XRegisterTag, 2, null)]
                );
                EmitSavedRecordField(2, column.Index, 2);
                EmitSavedColumnMap(
                    secondMap.Key,
                    2,
                    1,
                    badTable.Label
                );
                owner.EmitTuplePart(0, 0, 3);
                state.Check(this, 3, badState.Label);
                EmitOwnedRecordHeap(state.Width + 1, 4);
                EmitActionColumns(
                    finish,
                    XRegisterTag,
                    3,
                    2,
                    (a.Index, XRegisterTag, 1, TupleTypeBits),
                    (b.Index, XRegisterTag, 2, MapTypeBits)
                );
                owner.EmitTuplePart(0, 1, 3);
                owner.EmitConstant(constant, 1);
                owner.EmitConstant(prefix, 0);
                EmitProtectedProjectionTail(tail, frame - 4, at);
            };

            return true;
        }
    }
}
