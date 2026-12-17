using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Only register a key and the common projection at this stage. Deferred
        // rows must be fully checked as a group before an instruction is emitted.
        private static NestedTailRow? ReadDeferredColumn(Clause clause)
        {
            if (clause.Patterns is not [Erlang.Pattern.Literal { Value: Atom key }, var argument, _]
                || ReadActionShape(argument) is not { } shape)
            {
                return null;
            }

            int field = shape.Members is [var one] ? one.Index : 0;

            return new(
                clause,
                key,
                [],
                [],
                [null, new(
                    shape.Tag,
                    shape.Width,
                    field,
                    null,
                    null
                ), null],
                Deferred: true
            );
        }

        private bool PlanDeferredColumn(
            CursorFlow flow,
            CursorBlock entry,
            Clause[] rows,
            CursorBlock miss
        )
        {
            return rows switch
            {
                [var single] => PlanNestedColumnTransform(
                    flow,
                    entry,
                    single,
                    miss
                ),
                [var early, var later] => PlanNestedColumnMerge(
                    flow,
                    entry,
                    early,
                    later,
                    miss
                ),
                [var first, var middle, var last] => PlanNestedColumnAlternatives(
                    flow,
                    entry,
                    first,
                    middle,
                    last,
                    miss
                ),
                _ => false
            };
        }

        private bool PlanNestedEnvelope(CursorBlock entry, Clause row, CursorBlock miss)
        {
            if (row is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Literal { Value: Atom }, var input, Erlang.Pattern.Variable original],
                    Body: Expr.Tuple
                    {
                        Items: [var tag, var mode, Expr.Variable state, Expr.List
                        {
                            Tail: null,
                            Items: [Expr.Tuple { Items: [var action, var channel, Expr.Variable payload] }]
                        }]
                    }
                }
                || ReadActionShape(input) is not { Alias: null, Members: [{ Shape: Erlang.Pattern.Tuple { Items: [var record, var ignored] } }] }
                || !IsWildcard(ignored) || record is not AliasPattern alias
                || !TryReadPatternAlias(alias, out var saved, out var pattern)
                || !DistinctBindings(original, saved) || payload.Name != saved.Name || state.Name != original.Name
                || ReadNestedTailCheck(pattern, new([original.Name, saved.Name], StringComparer.Ordinal), true) is not { } check
                || ReadCheckedEventConstant(tag) is not { } outer || ReadCheckedEventConstant(mode) is not { } target
                || ReadCheckedEventConstant(action) is not { } inner || ReadCheckedEventConstant(channel) is not { } kind)
            {
                return false;
            }

            entry.Emit = () =>
            {
                EmitTupleArityGuard(4, 2, miss.Label);
                owner.EmitTuplePart(4, 0, 3);
                EmitNestedTailCheck(
                    check,
                    3,
                    4,
                    miss.Label
                );
                EmitOwnedRecordHeap(4 + 2 + 5, 4);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(inner);
                owner.LiteralOperand(kind);
                owner.Operand(XRegisterTag, 3);
                EmitWindowSingleton(XRegisterTag, 0, 0);
                owner.EmitTupleHeader(XRegisterTag, 4);
                owner.LiteralOperand(outer);
                owner.LiteralOperand(target);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
            };

            return true;
        }

        private CursorBlock PlaceColumnCatch(
            CursorFlow flow,
            NestedTailCatch handler,
            int token,
            int saved
        )
        {
            var propagate = new CursorBlock(() =>
            {
                owner.Op(Raise, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
            })
            {
                Incoming = true
            };
            var caught = new CursorBlock(() =>
            {
                owner.Op(TryCase, YRegisterTag, token);
                owner.EmitAtomTest(
                    0,
                    handler.Class.Name,
                    propagate.Label,
                    AtomTypeBits
                );
                EmitDetailRecordTest(
                    1,
                    handler.Record.Count,
                    handler.Record.Tag,
                    propagate.Label
                );
                ReloadOutgoingY(saved, 2);
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitConstant(handler.Prefix, 1);
                EmitProtectedProjectionTail(handler.Call, token + 1, owner.lastEmittedLine);
            })
            {
                Incoming = true
            };
            flow.Place(caught);
            flow.Place(propagate);

            return caught;
        }

        private bool PlanNestedColumnMerge(
            CursorFlow flow,
            CursorBlock entry,
            Clause quick,
            Clause later,
            CursorBlock miss
        )
        {
            if (ReadProjectedExit(quick) is not { } exit
                || later is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Literal { Value: Atom }, var input, var original],
                    Body: Expr.Try
                    {
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Tuple { Items: var fields }, Value: Expr.Call read } match,
                                Expr.Call { Arguments: [Expr.Variable forwarded, .., Expr.RecordUpdate { Fields: [var change] } next] } complete
                            ]
                        }
                    } scope
                }
                || ReadActionShape(input) is not { Alias: { } payload, Members.Length: 0 } request
                || !SameActionTag(request, exit.Request)
                || ReadActionShape(original) is not
                {
                    Alias: { } state, Members: [{ Shape: Erlang.Pattern.Variable config } options, var parent, var record,
                    { Shape: Erlang.Pattern.Variable prior } last]
                } root
                || !SameActionTag(root, exit.State) || parent.Index != exit.Column
                || ReadActionShape(parent.Shape) is not
                {
                    Alias: { } held, Members: [{ Shape: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable flag, var ignored] } } pair,
                    { Shape: Erlang.Pattern.Variable initial } basis]
                } shared
                || !SameActionTag(shared, exit.Test) || !IsWildcard(ignored)
                || ReadActionShape(record.Shape) is not { Alias: null, Members: [{ Shape: Erlang.Pattern.Variable id } lookup] } saved
                || !MatchesVariables(read.Arguments, [payload, config, prior, flag, id]) || !BindActionCall(ref read)
                || !BindActionCall(ref complete) || forwarded.Name != payload.Name || !root.Matches(next)
                || fields.Count < 2 || fields.Count + 1 >= FirstReservedXRegister || fields.Any(item => item is not Erlang.Pattern.Variable)
                || !MatchesVariables(complete.Arguments.Skip(1).SkipLast(1).ToArray(), fields.SkipLast(1).Cast<Erlang.Pattern.Variable>().ToArray())
                || change.Index != parent.Index
                || change.Value is not Expr.RecordUpdate
                {
                    Fields: [
                    {
                        Value: Expr.Call
                        {
                            Module: MapModuleNames.Module, DynamicRemote: false, Function: MapModuleNames.Merge
                        } combine
                    } patch]
                } edit
                || !shared.Matches(edit) || patch.Index != basis.Index
                || !MatchesVariables(combine.Arguments, [initial, (Erlang.Pattern.Variable)fields[^1]]))
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(
                names,
                payload,
                state,
                config,
                prior,
                held,
                flag,
                initial,
                id
            )
                || !BindOnce(names, fields.Cast<Erlang.Pattern.Variable>().ToArray())
                || ReadNestedTailCatch(scope, names, state) is not { } handler)
            {
                return false;
            }

            var badResult = ActionFailure(flow, match);
            var alternative = new CursorBlock { Incoming = true };
            flow.Place(alternative);
            const int token = 4;
            var caught = PlaceColumnCatch(
                flow,
                handler,
                token,
                2
            );
            entry.Emit = () =>
            {
                owner.EmitTuplePart(1, 0, 3);
                owner.EmitAtomTest(3, request.Tag.Name, miss.Label);
                root.Check(this, 2, miss.Label);
                owner.EmitTuplePart(2, exit.Column, 3);
                shared.Check(this, 3, miss.Label);
                owner.EmitTuplePart(3, exit.Probe, 4);
                owner.Op(ExactEqualTest, LabelTag, alternative.Label);
                owner.Operand(XRegisterTag, 4);
                owner.LiteralOperand(exit.Literal);
                owner.EmitTuplePart(2, exit.ReceiverIndex, 4);
                exit.Receiver.Check(this, 4, alternative.Label);
                exit.Emit(true);
            };
            alternative.Emit = () =>
            {
                owner.EmitTuplePart(3, pair.Index, 4);
                EmitTupleArityGuard(4, 2, miss.Label);
                owner.EmitTuplePart(2, record.Index, 5);
                saved.Check(this, 5, miss.Label);
                owner.EmitTuplePart(5, lookup.Index, 0);
                owner.EmitTuplePart(4, 0, 4);
                owner.EmitTuplePart(2, options.Index, 5);
                owner.EmitTuplePart(2, last.Index, 6);
                EmitFrameAllocation(7, token + 1);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(3, 1);
                SaveOutgoingX(2, 2);
                SaveOutgoingX(1, 3);
                owner.Op(TryEnter, YRegisterTag, token);
                owner.Operand(LabelTag, caught.Label);
                owner.EmitOrderedTailMoves([(3, 4), (2, 6), (4, 0), (0, 1), (1, 5)], []);
                var at = EmitBranchCall(read, owner.lastEmittedLine);
                SaveOutgoingX(0, 0);
                EmitTupleArityGuard(0, fields.Count, badResult.Label);
                owner.EmitTuplePart(0, fields.Count - 1, 1);
                EmitSavedRecordField(1, basis.Index, 0);
                at = EmitBranchCall(combine, at);
                EmitOwnedRecordHeap(shared.Width + root.Width + 2, 1);
                EmitStackRecordUpdateTo(
                    shared.Width,
                    1,
                    0,
                    true,
                    (basis.Index, XRegisterTag, 0, MapTypeBits)
                );
                EmitStackRecordUpdateTo(
                    root.Width,
                    2,
                    fields.Count,
                    true,
                    (parent.Index, XRegisterTag, 0, TupleTypeBits)
                );
                for (int index = 0; index < fields.Count - 1; index++)
                {
                    EmitSavedRecordField(0, index, index + 1);
                }

                ReloadOutgoingY(3, 0);
                ClearDetailSlots(0, 1, 3);
                EmitBranchCall(complete, at);
                owner.Op(TryEnd, YRegisterTag, token);
                owner.EmitFrameReturn(token + 1);
            };

            return true;
        }
    }
}
