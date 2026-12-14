using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record NestedTailCatch(
            Atom Class,
            EventRecord Record,
            Term Prefix,
            Expr.Call Call
        );

        private NestedTailCatch? ReadNestedTailCatch(Expr.Try attempt, NestedTailRow row) =>
            ReadNestedTailCatch(attempt, row.Names, row.Inputs[2]);

        private NestedTailCatch? ReadNestedTailCatch(Expr.Try attempt, HashSet<string> names, Erlang.Pattern.Variable state)
        {
            if (attempt is not
                {
                    After: null, Clauses.Count: 0,
                    Catches:
                    [
                    {
                        Guard: null,
                        Patterns:
                            [
                                Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom kind }, var reason, var stack]
                            }
                            ],
                        Body: Expr.Call { Arguments: [Expr.Variable caught, var prefix, Expr.Variable initial] } call
                    }
                    ]
                }
                || !IsWildcard(stack) || ReadEventRecord(reason) is not { Alias: { } alias, Fields.Count: 0 } record
                || !BindOnce(names, alias) || caught.Name != alias.Name || initial.Name != state.Name
                || ReadCheckedEventConstant(prefix) is not { } key
                || !TryResolveOrdinaryCallTarget(call, out var module) || module == ErlangModuleNames.Module)
            {
                return null;
            }

            return new(
                kind,
                record,
                key,
                call with
                {
                    Module = module
                }
            );
        }

        private Action? ReadNestedTailUpdate(CursorFlow flow, NestedTailRow row, CursorBlock propagate)
        {
            if (row.Inputs.Length != 3 || IsWildcard(row.Inputs[1])
                || ReadEventRecord(row.Source.Patterns[2]) is not { Alias: not null } state)
            {
                return null;
            }

            var end = row.Source.Body is Expr.Sequence { Items: [_, _, var last] } ? last : row.Source.Body;
            Term? selector = null;
            NestedTailCatch? handler = null;
            Expr.Call target;
            if (end is Expr.Try { Body: Expr.Call { Arguments.Count: 3 } invoke } attempt
                && ReadNestedTailCatch(attempt, row) is { } caught
                && TryResolveOrdinaryCallTarget(invoke, out var module) && module != ErlangModuleNames.Module)
            {
                target = invoke with
                {
                    Module = module
                };
                handler = caught;
            }
            else if (end is Expr.Call { Arguments: [var key, _, _, _] } forward
                && HasOrdinaryClosedTryTarget(forward) && ReadCheckedEventConstant(key) is { } initial)
            {
                target = forward;
                selector = initial;
            }
            else
            {
                return null;
            }

            if (target.Arguments is not [.., var selected, Expr.Variable item, var updated] || item.Name != row.Inputs[1].Name
                || !(selected is Expr.Variable tested && !IsWildcard(row.Inputs[0]) && tested.Name == row.Inputs[0].Name
                    || selected is Expr.Literal literal && literal.Value.Equals(row.Key)))
            {
                return null;
            }

            bool guarded = handler is not null;
            var catchBlock = new CursorBlock { Incoming = true };
            Action before;
            Action? inside = null;
            if (updated is Expr.RecordUpdate replacement && ReadNestedTailReplacement(row, replacement, guarded) is { } build)
            {
                before = build;
            }
            else if (ReferenceEquals(end, row.Source.Body) && updated is Expr.Call prepare
                && ReadNestedMapEdit(
                    flow,
                    row,
                    state,
                    prepare,
                    guarded
                ) is { } mapped)
            {
                before = mapped.Before;
                inside = mapped.Apply;
            }
            else
            {
                return null;
            }

            const int token = 2;
            const int frame = token + 1;
            if (handler is not null)
            {
                catchBlock.Emit = () =>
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
                    ReloadOutgoingY(0, 2);
                    owner.MoveToX0(XRegisterTag, 1);
                    owner.EmitConstant(handler.Prefix, 1);
                    EmitProtectedProjectionTail(handler.Call, frame, owner.lastEmittedLine);
                };
                flow.Place(catchBlock);
                flow.Place(propagate);
            }

            return () =>
            {
                before();
                if (guarded)
                {
                    owner.Op(TryEnter, YRegisterTag, token);
                    owner.Operand(LabelTag, catchBlock.Label);
                }

                inside?.Invoke();
                if (guarded)
                {
                    ReloadOutgoingY(1, 1);
                    if (inside is not null)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            2
                        );
                    }

                    ClearDetailSlots(1);
                    owner.EmitConstant(row.Key, 0);
                    EmitBranchCall(target, owner.lastEmittedLine);
                    owner.Op(TryEnd, YRegisterTag, token);
                    owner.EmitFrameReturn(frame);

                    return;
                }

                if (inside is null)
                {
                    owner.EmitConstant(row.Key, 1);
                    ReloadOutgoingY(1, 2);
                }
                else
                {
                    ReloadOutgoingY(0, 2);
                    owner.EmitConstant(row.Key, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        3
                    );
                }

                owner.EmitConstant(selector!, 0);
                EmitProtectedProjectionTail(target, inside is null ? 2 : 1, owner.lastEmittedLine);
            };
        }

        private (Action Before, Action Apply)? ReadNestedMapEdit(
            CursorFlow flow,
            NestedTailRow row,
            EventRecord state,
            Expr.Call prepare,
            bool guarded
        )
        {
            if (prepare.Arguments is not [Expr.RecordUpdate { Fields.Count: 2 } update]
                || !IsProjectedUpdate(update, state) || update.Arity >= RecordUpdateArityLimit
                || !TryResolveOrdinaryCallTarget(prepare, out var module) || module == ErlangModuleNames.Module
                || update.Fields.OrderBy(field => field.Index).ToArray() is not
                [
                {
                    Value: Expr.Map
                    {
                        Base: Expr.Variable source,
                        Fields: [{ Exact: false, Key: var key, Value: var value }]
                    } map
                } changed,
                { Value: Expr.Variable same } unchanged
                ]
                || !state.Fields.TryGetValue(source.Name, out int edit) || changed.Index != edit
                || !state.Fields.TryGetValue(same.Name, out int copy) || unchanged.Index != copy || copy == edit
                || !TryFoldSourceConstant(key, out var fieldName) || !TryFoldSourceConstant(value, out var fieldValue))
            {
                return null;
            }

            var error = new CursorBlock(() =>
            {
                var at = new BeamSourceLocation(map.FailureSourceFile, map.FailureSourceLine);
                if (guarded)
                {
                    EmitBadMapTuple(0);
                    owner.EmitLine(at);
                    owner.Op(ExternalCall, BeamWire.UnsignedTag, 1);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
                }
                else
                {
                    EmitIndexedBadMap(0, null, at);
                }
            })
            {
                Incoming = true
            };
            flow.Place(error);

            return (Before, Apply);

            void Before()
            {
                owner.EmitTuplePart(2, edit, 0);
                if (guarded)
                {
                    EmitFrameAllocation(row.Inputs.Length, 3);
                    SaveOutgoingX(2, 0);
                    SaveOutgoingX(1, 1);
                }
                else
                {
                    EmitMapTypeTest(0, error.Label);
                    EmitFrameAllocation(row.Inputs.Length, 1);
                    SaveOutgoingX(1, 0);
                }
            }

            void Apply()
            {
                if (guarded)
                {
                    EmitMapTypeTest(0, error.Label);
                }

                int live = guarded ? 1 : row.Inputs.Length;
                EmitMapInstruction(
                    false,
                    0,
                    0,
                    live,
                    1
                );
                owner.LiteralOperand(fieldName);
                owner.LiteralOperand(fieldValue);
                EmitOwnedRecordHeap(state.Count + 1, live);
                if (guarded)
                {
                    EmitSavedRecordField(0, copy, 1);
                    EmitStackRecordUpdateTo(
                        state.Count,
                        0,
                        0,
                        false,
                        (edit, XRegisterTag, 0, MapTypeBits),
                        (copy, XRegisterTag, 1, 0)
                    );
                }
                else
                {
                    owner.EmitTuplePart(2, copy, 1);
                    owner.Op(UpdateRecord, AtomTag, owner.Intern(CopyFreshRecordUpdateHint));
                    owner.Operand(BeamWire.UnsignedTag, state.Count);
                    owner.EmitTypedRegister(2, TupleTypeBits);
                    owner.Operand(XRegisterTag, 0);
                    owner.instructions.WriteByte(ExtendedListOperand);
                    owner.Operand(BeamWire.UnsignedTag, update.Fields.Count * 2);
                    owner.Operand(BeamWire.UnsignedTag, edit + 1);
                    owner.EmitTypedRegister(0, MapTypeBits);
                    owner.Operand(BeamWire.UnsignedTag, copy + 1);
                    owner.Operand(XRegisterTag, 1);
                }

                EmitBranchCall(prepare with
                {
                    Module = module
                }, owner.lastEmittedLine);
            }
        }
    }
}
