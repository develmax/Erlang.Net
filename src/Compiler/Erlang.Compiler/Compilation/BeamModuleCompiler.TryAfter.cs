using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitRecordTransferCleanup(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input, var carrier],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable rows,
                                Value: Expr.Call { Arguments: [Expr.Literal selector, Expr.Variable key] } lookup
                            },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable accumulator,
                                Value: Expr.Call
                                {
                                    Arguments: [Expr.Variable argument,
                                        Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable original,
                                        Fields: [{ Value: Expr.Call { Arguments: [Expr.Variable next, Expr.Variable prior] } replace } changed]
                                    } update]
                                } prepare
                            },
                            Expr.Try
                            {
                                Clauses.Count: 0, Catches.Count: 0,
                                Body: Expr.Call
                                {
                                    Arguments: [Expr.Fun { SelfName: null } callback, Expr.Variable start, Expr.Variable values]
                                } fold,
                                After: Expr.Call
                                {
                                    Arguments: [Expr.Literal target, Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable cleanupKey] }]
                                } cleanup
                            }]
                        }
                    }]
                || ReadSelectedRecordAlias(carrier, update.Name, update.Arity) is not { Item: Erlang.Pattern.Variable field } record
                || record.Field != changed.Index || original.Name != record.State.Name || prior.Name != field.Name
                || !DistinctBindings(
                    input,
                    record.State,
                    field,
                    rows,
                    accumulator
                )
                || key.Name != input.Name || argument.Name != input.Name || next.Name != input.Name
                || cleanupKey.Name != input.Name || start.Name != accumulator.Name || values.Name != rows.Name
                || !BindColumnCall(ref lookup) || !BindColumnCall(ref replace) || !BindColumnCall(ref prepare)
                || !BindColumnCall(ref fold) || !BindColumnCall(ref cleanup) || HasNestedDefinitions(callback))
            {
                return false;
            }

            var bindings = new Dictionary<string, Term>(StringComparer.Ordinal);
            foreach (var variable in new[] { input, record.State, field, rows, accumulator })
            {
                bindings.Add(variable.Name, Nil.Value);
            }

            if (ClosureCaptures.Capture(callback, bindings).Count != 0)
            {
                return false;
            }

            // The tested record remains live across the lookup. Sink the
            // projection to its first use instead of saving a second root.
            if (!HasProvenRecordInput(
                function,
                1,
                update.Name,
                update.Arity
            ))
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    1,
                    Term.A(update.Name),
                    update.Arity
                );
            }

            EmitFrameAllocation(function.Arity, 3);
            owner.InitStackSlot(0);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(1, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(selector.Value, 0);
            var at = EmitBranchCall(lookup, location);
            owner.EmitTuplePart(
                2,
                record.Field,
                1,
                YRegisterTag
            );
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(replace, at);
            EmitOwnedRecordHeap(update.Arity + 1, 1);
            EmitSingleRecordWrite(
                update.Arity,
                record.Field,
                YRegisterTag,
                2,
                XRegisterTag,
                1,
                update.Arity < RecordUpdateArityLimit ? ReuseRecordUpdateHint : CopyFreshRecordUpdateHint,
                () => owner.Operand(XRegisterTag, 0)
            );
            owner.InitStackSlot(2);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(prepare, at);
            EmitProtectedFoldCleanup(
                fold,
                callback,
                cleanup,
                target.Value,
                tag.Value,
                at
            );

            return true;
        }

        // A protected call whose cleanup only needs a surviving value
        // can share the slot of its consumed argument with the result.
        // On the exceptional edge the reason and trace must instead
        // survive the cleanup, which can itself raise.
        private void EmitProtectedFoldCleanup(
            Expr.Call fold,
            Expr.Fun callback,
            Expr.Call cleanup,
            Term target,
            Term tag,
            BeamSourceLocation previous
        )
        {
            owner.instructions.WriteByte(TestHeap);
            owner.EmitClosureHeap(0, 1, 1);
            EmitGeneralClosure(callback, heapChecked: true, destination: 1);
            EmitProtectedCallCleanup(
                fold,
                cleanup,
                target,
                previous,
                () =>
            {
                ReloadOutgoingY(0, 2);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.InitStackSlot(0);
            },
                tag,
                () => ReloadOutgoingY(0, 0)
            );
        }

        private void EmitProtectedCallCleanup(
            Expr.Call invoke,
            Expr.Call cleanup,
            Term target,
            BeamSourceLocation previous,
            Action emitArguments,
            Term? tag,
            Action emitResult
        )
        {
            const int result = 0;
            const int survivor = 1;
            const int token = 2;
            int handler = Label();
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            emitArguments();
            var at = EmitBranchCall(invoke, previous);
            SaveOutgoingX(0, result);
            owner.Op(TryEnd, YRegisterTag, token);

            // The last use of the cleanup argument releases its slot.
            // Move the result to the dead token before shrinking the frame.
            ReserveArgument(0);
            EmitArgument();
            owner.MoveRegister(
                YRegisterTag,
                result,
                YRegisterTag,
                token
            );
            EmitRangeTrim(2, 1);
            owner.EmitConstant(target, 0);
            EmitBranchCall(cleanup, at);
            emitResult();
            owner.EmitFrameReturn(1);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
            ReserveArgument(3);
            SaveOutgoingX(1, result);
            SaveOutgoingX(2, token);
            EmitArgument();
            owner.MoveRegister(
                YRegisterTag,
                result,
                YRegisterTag,
                survivor
            );
            EmitRangeTrim(1, 2);
            owner.EmitConstant(target, 0);
            EmitBranchCall(cleanup, tag is null ? CallLocation(cleanup, at) : at);
            owner.Op(Raise, YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);

            void ReserveArgument(int live)
            {
                if (tag is not null)
                {
                    EmitOwnedRecordHeap(3, live);
                }
            }

            void EmitArgument()
            {
                if (tag is null)
                {
                    ReloadOutgoingY(survivor, 1);

                    return;
                }

                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(tag);
                owner.Operand(YRegisterTag, survivor);
            }
        }

        private bool TryEmitDirectTryAfter(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [],
                    Body: Expr.Try
                    {
                        Clauses.Count: 0, Catches.Count: 0,
                        Body: Expr.Call { Module: not null, DynamicRemote: false, Arguments: [] } body,
                        After: Expr.Call { Module: not null, DynamicRemote: false, Arguments: [] } cleanup
                    }
                }])
            {
                return false;
            }

            int handler = Label();
            owner.Op(Allocate, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.InitStackSlot(0);
            owner.Op(TryEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, handler);
            owner.EmitCallLine(body, location);
            owner.EmitStaticRemoteCall(body);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            owner.Op(TryEnd, YRegisterTag, 1);
            var bodyLocation = CallLocation(body, location);
            owner.EmitCallLine(cleanup, bodyLocation);
            owner.EmitStaticRemoteCall(cleanup);
            Load(0);
            owner.EmitFrameReturn(2);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                YRegisterTag,
                1
            );
            owner.EmitLine(CallLocation(cleanup, bodyLocation));
            owner.EmitStaticRemoteCall(cleanup);
            owner.Op(Raise, YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);

            return true;
        }

        private void EmitTryAfter(Expr.Try expression, Expr cleanup)
        {
            var outerScope = new Dictionary<string, int>(variables, StringComparer.Ordinal);
            bool hasBranches = expression.Clauses.Count != 0 || expression.Catches.Count != 0;
            // The enclosed try owns a lower Y register than the cleanup handler.
            int? innerToken = hasBranches ? Slot() : null;
            int token = Slot();
            if (innerToken is int inner && inner > token)
            {
                innerToken = token;
                token = inner;
            }
            int handler = Label();
            int done = Label();
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            if (!hasBranches)
            {
                Expression(expression.Body);
            }
            else
            {
                ProtectedExpression(expression, innerToken);
            }

            int result = Save();
            owner.Op(TryEnd, YRegisterTag, token);
            variables = new(outerScope, StringComparer.Ordinal);
            Discard(cleanup, null);
            Load(result);
            JumpTo(done);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
            int reason = Slot();
            int trace = Slot();
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                reason
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                YRegisterTag,
                trace
            );
            variables = new(outerScope, StringComparer.Ordinal);
            Discard(cleanup, null);
            Load(trace);
            Load(reason, 1);
            owner.Op(Raise, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);

            Mark(done);
            variables = outerScope;
        }
    }
}
