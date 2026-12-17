using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ColumnScope(
            Expr.Try Attempt,
            Expr.Call Acquire,
            ActionShape Result,
            Expr Body,
            NestedTailCatch Handler
        );

        private ColumnScope? ReadColumnScope(
            Expr body,
            Erlang.Pattern.Variable current,
            Erlang.Pattern.Variable message,
            HashSet<string> names
        )
        {
            if (body is not Expr.Try
                {
                    Body: Expr.Call acquire,
                    Clauses: [{ Guard: null, Patterns: [var pattern], Body: var continuation }]
                } attempt
                || !MatchesVariables(acquire.Arguments, [current, message]) || !BindActionCall(ref acquire)
                || ReadActionShape(pattern) is not { Alias: not null } result
                || ReadNestedTailCatch(attempt with { Clauses = [] }, names, current) is not { } handler)
            {
                return null;
            }

            return new(
                attempt,
                acquire,
                result,
                continuation,
                handler
            );
        }

        private sealed record NestedPairProjection(
            Expr.Match Match,
            Expr.Call Read,
            Atom Tag,
            Erlang.Pattern.Variable Left,
            Erlang.Pattern.Variable Right
        );

        private NestedPairProjection? ReadNestedPairProjection(
            Expr expression,
            Erlang.Pattern.Variable left,
            Erlang.Pattern.Variable right,
            HashSet<string> names
        )
        {
            if (expression is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag },
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }]
                    },
                    Value: Expr.Call read
                } match
                || !BindOnce(names, a, b) || !MatchesVariables(read.Arguments, [left, right]) || !BindActionCall(ref read))
            {
                return null;
            }

            return new(
                match,
                read,
                tag,
                a,
                b
            );
        }

        private void EmitNestedPairProjection(NestedPairProjection pair, CursorBlock invalid, bool retained)
        {
            EmitDetailRecordTest(
                0,
                2,
                pair.Tag,
                invalid.Label
            );
            owner.EmitTuplePart(0, 1, 1);
            EmitTupleArityGuard(1, 2, invalid.Label);
            if (retained)
            {
                SaveRequestField(1, 0, 1);
                SaveRequestField(1, 1, 0);
            }
            else
            {
                owner.EmitTuplePart(1, 0, 0);
                owner.EmitTuplePart(1, 1, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
            }
        }

        // The first and last alternatives inspect the same field. The second
        // can fail late, so preserve the field in X3 until its last test.
        private bool PlanNestedColumnAlternatives(
            CursorFlow flow,
            CursorBlock entry,
            Clause initial,
            Clause middle,
            Clause last,
            CursorBlock miss
        )
        {
            if (ReadActionShape(last.Patterns[1]) is not { Alias: { } message, Members: [{ Shape: Erlang.Pattern.Variable field } item] } request
                || ReadActionShape(last.Patterns[2]) is not { Alias: { } root, Members: [var origin, var lookup] } state
                || ReadActionShape(origin.Shape) is not
                {
                    Alias: null, Members: [
                    { Shape: Erlang.Pattern.Variable left } first, { Shape: Erlang.Pattern.Variable right } second]
                } options
                || lookup.Shape is not MapPattern
                {
                    Fields: [
                    { Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Variable primary },
                    { Key: Expr.Literal { Value: Atom other }, Value: Erlang.Pattern.Variable secondary }
                    ]
                }
                || key.Equals(other)
                || last.Body is not Expr.Sequence
                {
                    Items: [var acquire, Expr.Case
                    {
                        Value: Expr.Call a,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Variable known], Body: Expr.Call firstTail },
                        {
                            Guard: null, Patterns: [var ignored], Body: Expr.Case
                            {
                                Value: Expr.Call b,
                                Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Variable again], Body: Expr.Call secondTail },
                                {
                                    Guard: null, Patterns: [var skip], Body: Expr.Call
                                    {
                                        Arguments: [var mode, Expr.RecordUpdate { Fields: [var edit] } update, Expr.Variable original]
                                    } fallback
                                }
                                ]
                            }
                        }
                        ]
                    }]
                }
                || !IsWildcard(ignored) || !IsWildcard(skip) || known.Name != field.Name || again.Name != field.Name
                || !BindActionCall(ref firstTail) || firstTail.Module is not null || !BindActionCall(ref secondTail) || secondTail.Module is not null
                || firstTail.Function != secondTail.Function || !MatchesVariables(firstTail.Arguments, [message, root])
                || !MatchesVariables(secondTail.Arguments, [message, root])
                || !BindActionCall(ref fallback) || !request.Matches(update) || original.Name != root.Name
                || ReadCheckedEventConstant(mode) is not { } prefix || !TryFoldSourceConstant(edit.Value, out var replacement))
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(
                names,
                message,
                field,
                root,
                left,
                right,
                primary,
                secondary
            )
                || ReadNestedPairProjection(
                    acquire,
                    left,
                    right,
                    names
                ) is not { } pair
                || !MatchesVariables(a.Arguments, [primary, pair.Left, pair.Right, message]) || !BindActionCall(ref a)
                || !MatchesVariables(b.Arguments, [secondary, pair.Left, pair.Right, message]) || !BindActionCall(ref b))
            {
                return false;
            }

            var retry = new CursorBlock { Incoming = true };
            var final = new CursorBlock { Incoming = true };
            if (!PlanNestedColumnAcquire(
                flow,
                entry,
                initial,
                miss,
                retry,
                request,
                item.Index,
                state
            ))
            {
                return false;
            }

            flow.Place(retry);
            if (!PlanNestedColumnReply(
                flow,
                retry,
                middle,
                miss,
                final,
                request,
                state
            ))
            {
                return false;
            }

            var badPair = ActionFailure(flow, pair.Match);
            var accepted = new CursorBlock { Incoming = true };
            var exhausted = new CursorBlock { Incoming = true };
            const int frame = 7;
            final.Emit = () =>
            {
                owner.EmitTuplePart(2, origin.Index, 4);
                options.Check(this, 4, miss.Label);
                owner.EmitTuplePart(2, lookup.Index, 5);
                EmitMapTest(5, miss.Label);
                EmitKnownMapFields(
                    XRegisterTag,
                    5,
                    miss.Label,
                    (other, XRegisterTag, 5),
                    (key, XRegisterTag, 6)
                );
                EmitFrameAllocation(7, frame);
                EmitFrameInitialization(0, 2);
                SaveOutgoingX(6, 2);
                SaveOutgoingX(5, 3);
                SaveOutgoingX(3, 4);
                SaveOutgoingX(2, 5);
                SaveOutgoingX(1, 6);
                owner.EmitTuplePart(4, first.Index, 0);
                owner.EmitTuplePart(4, second.Index, 1);
                var at = EmitBranchCall(pair.Read, owner.lastEmittedLine);
                EmitNestedPairProjection(pair, badPair, true);
                Check(
                    a,
                    2,
                    [2],
                    ExactNotEqualTest,
                    accepted
                );
                Check(
                    b,
                    3,
                    [0, 1, 3],
                    ExactEqualTest,
                    exhausted
                );

                void Check(
                    Expr.Call invoke,
                    int slot,
                    int[] dead,
                    byte test,
                    CursorBlock branch
                )
                {
                    ReloadOutgoingY(0, 2);
                    ReloadOutgoingY(1, 1);
                    ReloadOutgoingY(6, 3);
                    ReloadOutgoingY(slot, 0);
                    owner.EmitSlotKills(dead);
                    at = EmitBranchCall(invoke, at);
                    owner.Op(test, LabelTag, branch.Label);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(YRegisterTag, 4);
                }
            };
            accepted.Emit = () =>
            {
                ReloadOutgoingY(5, 1);
                ReloadOutgoingY(6, 0);
                EmitProtectedProjectionTail(firstTail, frame, owner.lastEmittedLine);
            };
            exhausted.Emit = () =>
            {
                EmitOwnedRecordHeap(request.Width + 1, 0);
                EmitOwnedRecordUpdate(
                    request.Width,
                    YRegisterTag,
                    6,
                    1,
                    [(edit.Index, 0, 0, replacement)]
                );
                ReloadOutgoingY(5, 2);
                owner.EmitConstant(prefix, 0);
                EmitProtectedProjectionTail(fallback, frame, owner.lastEmittedLine);
            };
            flow.Place(final);
            flow.Place(accepted);
            flow.Place(exhausted);

            return true;
        }

        private bool PlanNestedColumnAcquire(
            CursorFlow flow,
            CursorBlock entry,
            Clause row,
            CursorBlock miss,
            CursorBlock retry,
            ActionShape request,
            int shared,
            ActionShape state
        )
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (ReadActionShape(row.Patterns[1]) is not
                { Alias: { } message, Members: [{ Shape: Erlang.Pattern.Variable selected } value, var probe] } actual
                || !SameActionTag(request, actual) || probe.Index != shared
                || ReadNestedTailCheck(probe.Shape, names, false) is not { Literal: { } literal }
                || ReadActionShape(row.Patterns[2]) is not
                { Alias: { } root, Members: [var origin, { Shape: Erlang.Pattern.Variable current } context, var lookup] } input
                || !SameActionTag(input, state)
                || ReadActionShape(origin.Shape) is not
                {
                    Alias: null, Members: [
                    { Shape: Erlang.Pattern.Variable left } first, { Shape: Erlang.Pattern.Variable right } second]
                } options
                || lookup.Shape is not MapPattern
                { Fields: [{ Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Variable detail }] }
                || !BindOnce(
                    names,
                    message,
                    selected,
                    root,
                    current,
                    left,
                    right,
                    detail
                )
                || ReadColumnScope(
                    row.Body,
                    root,
                    message,
                    names
                ) is not
                {
                    Result: { Alias: { } initial, Members.Length: 0 } returned, Body: Expr.Sequence
                    {
                        Items: [
                            var project,
                            Expr.Match { Pattern: Erlang.Pattern.Variable intermediate, Value: Expr.Call invoke },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result,
                            Value: Expr.Call { Arguments: [Expr.Variable argument, var literalValue] } combine
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable prepared,
                            Value: Expr.Call { Arguments: [Expr.RecordUpdate { Fields: [var update] } next] } prepare
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable product, Erlang.Pattern.Variable extra] },
                            Value: Expr.Call send
                        } match,
                            Expr.Match { Pattern: var pattern, Value: Expr.Variable candidate } check,
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable edited, Value: Expr.RecordUpdate
                            { Fields: [{ Value: Expr.Call { Arguments.Count: 0 } create } patch] } install
                        },
                            Expr.Call
                        {
                            Arguments: [var selector, var marker, Expr.RecordUpdate
                            { Fields: [{ Value: Expr.Variable output } change] } finish, Expr.Variable more]
                        } tail
                        ]
                    }
                } scope
                || ReadNestedPairProjection(
                    project,
                    left,
                    right,
                    names
                ) is not { } pair
                || !MatchesVariables(invoke.Arguments, [detail, pair.Left, pair.Right, message]) || !BindActionCall(ref invoke)
                || intermediate.Name != argument.Name || !TryFoldSourceConstant(literalValue, out var constant)
                || !BindActionCall(ref combine) || !returned.Matches(next) || !BindActionCall(ref prepare)
                || update.Value is not Expr.RecordUpdate { Fields: [{ Value: Expr.Variable source } target] } nested
                || !IsEventUpdate(nested, current) || source.Name != selected.Name
                || !MatchesVariables(send.Arguments, [result, prepared]) || !BindActionCall(ref send)
                || candidate.Name != product.Name || ReadActionShape(pattern) is not
                { Alias: null, Members: [{ Shape: Erlang.Pattern.Variable old } part] } basis
                || !IsEventUpdate(install, old) || !BindActionCall(ref create)
                || !basis.Matches(finish, product) || output.Name != edited.Name || more.Name != extra.Name
                || ReadCheckedEventConstant(selector) is not { } prefix || ReadCheckedEventConstant(marker) is not { } suffix
                || !BindActionCall(ref tail)
                || !BindOnce(
                    names,
                    initial,
                    intermediate,
                    result,
                    prepared,
                    product,
                    extra,
                    old,
                    edited
                ))
            {
                return false;
            }

            const int token = 5;
            var badPart = ActionFailure(flow, install, 1);
            var badShape = new CursorBlock(() =>
            {
                owner.EmitLine(new(check.PreprocessorFile ?? location.File, check.SourceLine));
                owner.Op(BadMatch, YRegisterTag, token);
            })
            {
                Incoming = true
            };
            flow.Fail(badShape);
            var badResult = ActionFailure(flow, match);
            var badContext = ActionFailure(flow, nested, 1);
            var badPair = ActionFailure(flow, pair.Match);
            var invalid = ActionFailure(
                flow,
                0,
                scope.Attempt.SourceLine,
                scope.Attempt.PreprocessorFile,
                TryCaseEnd
            );
            var caught = PlaceColumnCatch(
                flow,
                scope.Handler,
                token,
                3
            );
            entry.Emit = () =>
            {
                owner.EmitTuplePart(1, 0, 3);
                owner.EmitAtomTest(3, request.Tag.Name, miss.Label);
                owner.EmitTuplePart(1, shared, 3);
                owner.Op(ExactEqualTest, LabelTag, retry.Label);
                owner.Operand(XRegisterTag, 3);
                owner.LiteralOperand(literal);
                state.Check(this, 2, miss.Label);
                owner.EmitTuplePart(2, origin.Index, 4);
                options.Check(this, 4, retry.Label);
                owner.EmitTuplePart(2, lookup.Index, 5);
                EmitMapTest(5, retry.Label);
                EmitKnownMapFields(
                    XRegisterTag,
                    5,
                    retry.Label,
                    (key, XRegisterTag, 5)
                );
                EmitFrameAllocation(6, token + 1);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(5, 1);
                SaveOutgoingX(4, 2);
                SaveOutgoingX(2, 3);
                SaveOutgoingX(1, 4);
                owner.Op(TryEnter, YRegisterTag, token);
                owner.Operand(LabelTag, caught.Label);
                owner.MoveToX0(XRegisterTag, 2);
                var at = EmitBranchCall(scope.Acquire, owner.lastEmittedLine);
                SaveOutgoingX(0, 0);
                owner.Op(TryEnd, YRegisterTag, token);
                returned.Check(this, 0, invalid.Label);

                EmitSavedRecordField(2, first.Index, 0);
                EmitSavedRecordField(2, second.Index, 1);
                ClearDetailSlots(2);
                at = EmitBranchCall(pair.Read, at);
                EmitNestedPairProjection(pair, badPair, false);
                ReloadOutgoingY(4, 3);
                ReloadOutgoingY(1, 0);
                ClearDetailSlots(1);
                at = EmitBranchCall(invoke, at);
                owner.EmitConstant(constant, 1);
                at = EmitBranchCall(combine, at);

                EmitSavedRecordField(3, context.Index, 1);
                SaveOutgoingX(0, token);
                EmitDetailRecordTest(
                    1,
                    nested.Arity,
                    Term.A(nested.Name),
                    badContext.Label
                );
                EmitOwnedRecordHeap(nested.Arity + returned.Width + 2, 2);
                EmitSavedRecordField(4, value.Index, 0);
                EmitOwnedRecordUpdate(
                    nested.Arity,
                    XRegisterTag,
                    1,
                    0,
                    [(target.Index, XRegisterTag, 0, null)]
                );
                EmitStackRecordUpdateTo(
                    returned.Width,
                    0,
                    0,
                    true,
                    (update.Index, XRegisterTag, 0, TupleTypeBits)
                );
                ClearDetailSlots(0, 3, 4);
                at = EmitBranchCall(prepare, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(token, 0);
                ClearDetailSlots(token);
                at = EmitBranchCall(send, at);

                EmitTupleArityGuard(0, 2, badResult.Label);
                SaveRequestField(0, 0, token);
                SaveRequestField(0, 1, 4);
                owner.Op(IsTaggedTuple, LabelTag, badShape.Label);
                owner.Operand(YRegisterTag, token);
                owner.Operand(BeamWire.UnsignedTag, basis.Width);
                owner.LiteralOperand(basis.Tag);
                at = EmitBranchCall(create, at);
                EmitSavedRecordField(token, part.Index, 1);
                EmitDetailRecordTest(
                    1,
                    install.Arity,
                    Term.A(install.Name),
                    badPart.Label
                );
                EmitOwnedRecordHeap(install.Arity + basis.Width + 2, 2);
                EmitOwnedRecordUpdate(
                    install.Arity,
                    XRegisterTag,
                    1,
                    0,
                    [(patch.Index, XRegisterTag, 0, null)]
                );
                EmitStackRecordUpdateTo(
                    basis.Width,
                    token,
                    2,
                    true,
                    (change.Index, XRegisterTag, 0, TupleTypeBits)
                );
                owner.EmitConstant(suffix, 1);
                ReloadOutgoingY(4, 3);
                owner.EmitConstant(prefix, 0);
                EmitProtectedProjectionTail(tail, token + 1, at);
            };

            return true;
        }

        // Only the call is protected. The projection of the new receiver
        // belongs to the success continuation and can still fail independently.
        private bool PlanNestedColumnReply(
            CursorFlow flow,
            CursorBlock entry,
            Clause row,
            CursorBlock miss,
            CursorBlock retry,
            ActionShape request,
            ActionShape state
        )
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (ReadActionShape(row.Patterns[1]) is not
                {
                    Alias: { } message, Members: [
                    { Shape: Erlang.Pattern.Variable input } selected]
                } actual
                || !SameActionTag(actual, request)
                || ReadActionShape(row.Patterns[2]) is not { Alias: { } root, Members: [var branch, var receiver] } original
                || !SameActionTag(original, state)
                || ReadActionShape(branch.Shape) is not { Alias: null, Members: [{ Shape: Erlang.Pattern.Literal expected } probe] } control
                || ReadActionShape(receiver.Shape) is not { Alias: null, Members: [{ Shape: Erlang.Pattern.Variable address } column] } saved
                || !BindOnce(
                    names,
                    root,
                    message,
                    input,
                    address
                )
                || ReadColumnScope(
                    row.Body,
                    root,
                    message,
                    names
                ) is not
                {
                    Result: { Alias: { } basis, Members: [{ Shape: Erlang.Pattern.Variable current } target] } returned,
                    Body: Expr.Tuple
                    {
                        Items: [var type, var key, Expr.RecordUpdate { Fields: [var patch] } update,
                            Expr.List
                        {
                            Tail: null, Items: [var deferred,
                                Expr.Tuple { Items: [var send, Expr.Variable who, Expr.Tuple { Items: [var status, Expr.Variable field] }] }]
                        }]
                    }
                } scope
                || !BindOnce(names, basis, current) || !returned.Matches(update)
                || patch.Value is not Expr.RecordUpdate { Fields: [var change] } edit
                || !IsEventUpdate(edit, current) || who.Name != address.Name || field.Name != input.Name
                || !TryFoldSourceConstant(type, out var outer) || !TryFoldSourceConstant(key, out var selector)
                || !TryFoldSourceConstant(deferred, out var first) || !TryFoldSourceConstant(send, out var second)
                || !TryFoldSourceConstant(status, out var reply) || !TryFoldSourceConstant(change.Value, out var replacement))
            {
                return false;
            }

            const int token = 3;
            var badRecord = ActionFailure(flow, edit, 1);
            var invalid = ActionFailure(
                flow,
                0,
                scope.Attempt.SourceLine,
                scope.Attempt.PreprocessorFile,
                TryCaseEnd
            );
            var caught = PlaceColumnCatch(
                flow,
                scope.Handler,
                token,
                1
            );
            entry.Emit = () =>
            {
                state.Check(this, 2, miss.Label);
                owner.EmitTuplePart(2, branch.Index, 4);
                control.Check(this, 4, retry.Label);
                owner.EmitTuplePart(4, probe.Index, 4);
                owner.Op(ExactEqualTest, LabelTag, retry.Label);
                owner.Operand(XRegisterTag, 4);
                owner.LiteralOperand(expected.Value);
                owner.EmitTuplePart(2, receiver.Index, 4);
                saved.Check(this, 4, retry.Label);

                EmitFrameAllocation(5, token + 1);
                SaveOutgoingX(4, 0);
                SaveOutgoingX(2, 1);
                SaveOutgoingX(1, 2);
                owner.Op(TryEnter, YRegisterTag, token);
                owner.Operand(LabelTag, caught.Label);
                owner.MoveToX0(XRegisterTag, 2);
                EmitBranchCall(scope.Acquire, owner.lastEmittedLine);
                owner.Op(TryEnd, YRegisterTag, token);

                returned.Check(this, 0, invalid.Label);
                owner.EmitTuplePart(0, target.Index, 1);
                EmitDetailRecordTest(
                    1,
                    edit.Arity,
                    Term.A(edit.Name),
                    badRecord.Label
                );
                EmitOwnedRecordHeap(edit.Arity + returned.Width + 2 + 3 + 4 + ConsHeapWords * 2 + 5, 2);
                EmitOwnedRecordUpdate(
                    edit.Arity,
                    XRegisterTag,
                    1,
                    1,
                    [(change.Index, 0, 0, replacement)]
                );
                EmitOwnedRecordUpdate(
                    returned.Width,
                    XRegisterTag,
                    0,
                    0,
                    [(patch.Index, XRegisterTag, 1, null)],
                    operandType: TupleTypeBits
                );
                EmitSavedRecordField(0, column.Index, 1);
                EmitSavedRecordField(2, selected.Index, 2);
                owner.EmitTupleHeader(XRegisterTag, 2, 2);
                owner.LiteralOperand(reply);
                owner.Operand(XRegisterTag, 2);
                owner.EmitTupleHeader(XRegisterTag, 3, 1);
                owner.LiteralOperand(second);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 2);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                EmitBranchCons(() => owner.LiteralOperand(first), 1, 1);
                owner.EmitTupleHeader(XRegisterTag, 4);
                owner.LiteralOperand(outer);
                owner.LiteralOperand(selector);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.EmitFrameReturn(token + 1);
            };

            return true;
        }
    }
}
