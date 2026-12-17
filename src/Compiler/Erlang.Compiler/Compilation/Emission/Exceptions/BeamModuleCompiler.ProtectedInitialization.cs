using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RetainedInputRefinement(
            Expr.Match Match,
            int[] Saved,
            Func<BeamSourceLocation, int, int, BeamSourceLocation> Emit
        );

        private EntryCall? ReadFinalStateCall(Expr.Call call, Erlang.Pattern.Variable state)
        {
            if (call.Arguments.Count is < 2 or >= FirstReservedXRegister
                || call.Arguments[^1] is not Expr.Variable value || value.Name != state.Name
                || !TryResolveOrdinaryCallTarget(call, out var module))
            {
                return null;
            }
            var constants = new List<(int Destination, Term Value)>();
            foreach (var argument in call.Arguments.SkipLast(1))
            {
                if (!TryFoldSourceConstant(argument, out var literal))
                {
                    return null;
                }
                constants.Add((constants.Count, literal));
            }

            return new(
                call,
                module,
                [],
                constants
            );
        }

        private Expr.Call? ReadConstantInputEffect(Expr expression)
        {
            if (expression is not Expr.Call { DynamicRemote: false, Arguments.Count: > 0 and < FirstReservedXRegister } call
                || !call.Arguments.All(argument => TryFoldSourceConstant(argument, out _)))
            {
                return null;
            }
            if (TryResolveOrdinaryCallTarget(call, out var module))
            {
                return call with
                {
                    Module = module
                };
            }

            return IsConstantSequenceBif(call) && owner.ResolvesErlangBif(call) ? call with
            {
                Module = ErlangModuleNames.Module
            } : null;
        }

        private BeamSourceLocation EmitConstantInputEffect(Expr.Call call, BeamSourceLocation at)
        {
            for (int i = call.Arguments.Count - 1; i >= 0; i--)
            {
                TryFoldSourceConstant(call.Arguments[i], out var value);
                owner.EmitConstant(value, i);
            }

            return EmitBranchCall(call, at);
        }

        private bool TryEmitProtectedInitialization(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Tail: null, Items: var parameters }],
                    Body: Expr.Sequence { Items: var body }
                }] || parameters.Count < 3 || parameters.Count + 1 >= FirstReservedXRegister
                || parameters.Any(parameter => parameter is not Erlang.Pattern.Variable)
                || body.Count < 4 || body[^1] is not Expr.Try
                {
                    After: null, Catches: [
                        {
                            Guard: null,
                            Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable reason, var trace] }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Tuple catchShape, Value: Expr.Variable catchValue },
                                Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable updated, Value: Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable from, Fields: [
                                        {
                                            Index: var index, Value: Expr.Map
                                            {
                                                Base: Expr.Variable map,
                                                Fields: [{ Exact: false, Key: var key, Value: Expr.Variable caught }]
                                            } change
                                        }]
                                    } recovery
                                },
                                Expr.Call error
                            ]
                            }
                        }]
                } attempt || !IsEffectWildcard(trace)
                || recovery.Arity >= RecordUpdateArityLimit || !TryFoldSourceConstant(key, out var mapKey)
                || !ReadOnlyField(catchShape, out int mapField, out var catchTag)
                || catchShape.Items[mapField] is not Erlang.Pattern.Variable current || map.Name != current.Name
                || reason.Name != caught.Name || ReadFinalStateCall(error, updated) is not { } onError)
            {
                return false;
            }

            var args = parameters.Cast<Erlang.Pattern.Variable>().ToArray();
            var names = new HashSet<string>(StringComparer.Ordinal);
            int start = body.TakeWhile(item => item is Expr.Call).Count();
            var initial = body.Skip(start).SkipLast(1).ToArray();
            if (!BindOnce(names, args) || initial is not [
                Expr.Match { Pattern: Erlang.Pattern.Variable state, Value: Expr.Call construct },
                Expr.Match { Pattern: Erlang.Pattern.Tuple root, Value: Expr.Variable origin } match,
                Expr.Binary
                {
                    Operator: ErlangOperators.Send, Left: Expr.Variable receiver,
                    Right: Expr.Tuple { Items: [Expr.Call self, var tag, Expr.Variable sent] }
                } signal, ..]
                || !TryResolveOrdinaryCallTarget(construct, out var target) || !MatchesVariables(construct.Arguments, args)
                || !ReadOnlyField(root, out int child, out var outerTag)
                || root.Items[child] is not Erlang.Pattern.Tuple nested
                || !ReadOnlyField(nested, out int part, out var innerTag)
                || nested.Items[part] is not Erlang.Pattern.Variable binding || !BindOnce(names, state, binding)
                || sent.Name != binding.Name || !IsReceiverSelf(self) || !TryFoldSourceConstant(tag, out var marker)
                || state.Name != origin.Name || catchValue.Name != state.Name || from.Name != state.Name
                || outerTag.Name != catchTag.Name || recovery.Name != outerTag.Name || recovery.Arity != root.Items.Count
                || catchShape.Items.Count != root.Items.Count || index <= 0 || index >= recovery.Arity
                || !BindOnce(
                    new HashSet<string>(names, StringComparer.Ordinal),
                    reason,
                    current,
                    updated
                ))
            {
                return false;
            }

            int recipient = Array.FindIndex(args, parameter => parameter.Name == receiver.Name);
            if (recipient <= 0)
            {
                return false;
            }

            var before = new List<Expr.Call>();
            var after = new List<Expr.Call>();
            foreach (var expr in body.Take(start))
            {
                if (ReadConstantInputEffect(expr) is not { } action)
                {
                    return false;
                }
                before.Add(action);
            }
            foreach (var expr in initial.Skip(3))
            {
                if (ReadConstantInputEffect(expr) is not { } action)
                {
                    return false;
                }
                after.Add(action);
            }

            bool inside = attempt.Clauses.Count == 0;
            Expr.Call invoke;
            Expr.Call? setup = null;
            Expr.Call success;
            Erlang.Pattern.Variable result;
            RetainedInputRefinement? refinement = null;
            if (!inside && attempt.Body is Expr.Call once && attempt.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable checkedState], Body: Expr.Sequence { Items: [Expr.Call prepare, Expr.Call tail] }
                }])
            {
                invoke = once;
                setup = prepare;
                success = tail;
                result = checkedState;
            }
            else if (inside && attempt.Body is Expr.Sequence { Items: [Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call call }, Expr.Call loop] })
            {
                invoke = call;
                result = bound;
                success = loop;
            }
            else if (inside && attempt.Body is Expr.Sequence
            {
                Items: [
                Expr.Match assignment, Expr.Match first, Expr.Match second,
                Expr.Match { Pattern: Erlang.Pattern.Variable outcome, Value: Expr.RecordUpdate update },
                Expr.Call initialize, Expr.Call resume
            ]
            } && before.Count == 0)
            {
                refinement = ReadRetainedInputRefinement(
                    assignment,
                    first,
                    second,
                    update,
                    args,
                    names,
                    out invoke
                );
                if (refinement is null)
                {
                    return false;
                }
                result = outcome;
                setup = initialize;
                success = resume;
            }
            else
            {
                return false;
            }

            if (!BindOnce(names, result) || ReadFinalStateCall(success, result) is not { } onSuccess
                || invoke.Arguments is not [
                    Expr.RecordAccess { Value: Expr.Variable input } projection, Expr.Variable parameter, Expr.Variable copy
                ]
                || input.Name != state.Name || projection.Name != outerTag.Name || projection.Arity != root.Items.Count
                || copy.Name != state.Name || parameter.Name != args[0].Name
                || !TryResolveOrdinaryCallTarget(invoke, out var module))
            {
                return false;
            }
            if (setup is not null)
            {
                if (!MatchesVariables(setup.Arguments, result) || !TryResolveOrdinaryCallTarget(setup, out var setupModule))
                {
                    return false;
                }
                setup = setup with
                {
                    Module = setupModule
                };
            }

            // Values crossing an earlier call need stack locations immediately.
            // Otherwise save only the projected arguments used after construction.
            int width = args.Length;
            int[] retained = refinement?.Saved ?? [];
            int stateSlot = before.Count > 0 ? width - 3 : refinement is null ? 0 : 1;
            int slots = before.Count > 0 ? width : stateSlot + retained.Length + 3;
            int parameterSlot = slots - 2;
            int token = slots - 1;
            int destination = before.Count > 0 ? SavedInput(recipient) : token;
            if (destination == stateSlot)
            {
                return false;
            }

            int caughtException = Label();
            int badMap = Label();
            int propagate = Label();
            int badResult = refinement is null ? -1 : Label();
            int badInput = Label();
            var at = location;
            for (int i = 0; i < width; i++)
            {
                int cursor = i == 0 ? 0 : 2;
                owner.EmitNonemptyList(cursor, failure);
                owner.EmitListParts(
                    cursor,
                    XRegisterTag,
                    Register(i),
                    XRegisterTag,
                    2
                );
            }
            owner.EmitNilTest(XRegisterTag, 2, failure);
            EmitFrameAllocation(width + 2, slots);
            if (before.Count > 0)
            {
                for (int i = width - 1; i >= 2; i--)
                {
                    SaveOutgoingX(Register(i), SavedInput(i));
                }
                SaveOutgoingX(Register(0), parameterSlot);
                SaveOutgoingX(Register(1), token);
                foreach (var action in before)
                {
                    at = EmitConstantInputEffect(action, at);
                }
                for (int i = width - 1; i >= 1; i--)
                {
                    ReloadOutgoingY(SavedInput(i), i);
                }
                owner.EmitSlotKills([.. Enumerable.Range(0, width).Where(slot => slot != parameterSlot && slot != destination)]);
                ReloadOutgoingY(parameterSlot, 0);
            }
            else
            {
                EmitFrameInitialization(0, stateSlot + 1);
                for (int i = retained.Length - 1; i >= 0; i--)
                {
                    SaveOutgoingX(Register(retained[i]), parameterSlot - 1 - i);
                }
                SaveOutgoingX(Register(0), parameterSlot);
                SaveOutgoingX(Register(recipient), destination);
                for (int i = 2; i < width; i += 2)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        Register(i),
                        XRegisterTag,
                        i
                    );
                }
                owner.MoveToX0(XRegisterTag, Register(0));
                for (int i = 1; i < width; i += 2)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        Register(i),
                        XRegisterTag,
                        i
                    );
                }
            }
            at = EmitBranchCall(construct with
            {
                Module = target
            }, at);
            SaveOutgoingX(0, stateSlot);
            owner.EmitRecordTest(
                badInput,
                XRegisterTag,
                0,
                outerTag,
                root.Items.Count
            );
            owner.EmitTuplePart(0, child, 0);
            owner.EmitRecordTest(
                badInput,
                XRegisterTag,
                0,
                innerTag,
                nested.Items.Count
            );
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTuplePart(0, part, 0);
            EmitReceiverSelf(1);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(marker);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(destination, 0);
            owner.EmitSlotKills([destination]);
            owner.EmitArithmeticLine(signal.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            foreach (var action in after)
            {
                at = EmitConstantInputEffect(action, at);
            }

            // The original record already matched above, so this pure
            // projection cannot raise and precedes installation of the tag.
            EmitSavedRecordField(stateSlot, projection.Index, 0);
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, caughtException);
            ReloadOutgoingY(stateSlot, 2);
            ReloadOutgoingY(parameterSlot, 1);
            owner.EmitSlotKills([parameterSlot]);
            at = EmitBranchCall(invoke with
            {
                Module = module
            }, at);
            if (refinement is not null)
            {
                at = refinement.Emit(at, parameterSlot, badResult);
            }
            if (!inside)
            {
                SaveOutgoingX(0, parameterSlot);
                owner.Op(TryEnd, YRegisterTag, token);
                owner.MoveRegister(
                    YRegisterTag,
                    parameterSlot,
                    YRegisterTag,
                    token
                );
                EmitRangeTrim(token, 1);
            }
            if (setup is not null)
            {
                at = EmitBranchCall(setup, at);
            }

            for (int i = onSuccess.Constants.Count - 1; i > 0; i--)
            {
                owner.EmitConstant(onSuccess.Constants[i].Value, i);
            }
            if (setup is null)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    onSuccess.Constants.Count
                );
            }
            else
            {
                ReloadOutgoingY(inside ? parameterSlot : 0, onSuccess.Constants.Count);
                if (inside)
                {
                    owner.EmitSlotKills([parameterSlot]);
                }
            }
            owner.EmitConstant(onSuccess.Constants[0].Value, 0);
            if (inside)
            {
                EmitBranchCall(success with
                {
                    Module = onSuccess.Module
                }, at);
                owner.Op(TryEnd, YRegisterTag, token);
                owner.EmitFrameReturn(slots);
            }
            else
            {
                EmitPreparedFrameTail(onSuccess, at, 1);
            }

            EmitMatchedExceptionClass(
                caughtException,
                token,
                kind,
                propagate
            );
            EmitSavedRecordField(stateSlot, mapField, 0);
            owner.Op(IsMap, LabelTag, badMap);
            owner.Operand(XRegisterTag, 0);
            owner.Op(PutMapAssoc, LabelTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(mapKey);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(recovery.Arity + 1, 1);
            EmitOwnedRecordUpdate(
                recovery.Arity,
                YRegisterTag,
                stateSlot,
                onError.Constants.Count,
                [(index, XRegisterTag, 0, null)],
                operandType: MapTypeBits
            );
            for (int i = 1; i < onError.Constants.Count; i++)
            {
                owner.EmitConstant(onError.Constants[i].Value, i);
            }
            owner.EmitConstant(onError.Constants[0].Value, 0);
            EmitPreparedFrameTail(onError, location, slots);
            Mark(badMap);
            EmitBadMapTuple(0);
            owner.EmitLine(new BeamSourceLocation(
                change.FailureSourceFile ?? recovery.FailureSourceFile ?? location.File,
                change.FailureSourceLine > 0 ? change.FailureSourceLine : recovery.FailureSourceLine
            ));
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, slots);
            EmitUncaughtException(propagate);
            if (refinement is not null)
            {
                EmitColumnMatchFailure(
                    badResult,
                    refinement.Match,
                    YRegisterTag,
                    parameterSlot
                );
            }
            EmitColumnMatchFailure(
                badInput,
                match,
                YRegisterTag,
                stateSlot
            );

            return true;

            static int Register(int input) => input == 0 ? 1 : input + 2;

            int SavedInput(int input) => input == 1 ? token : width - 1 - input;
        }


        // Split a nested pattern into projections whose containing record
        // must survive the first call and those consumed at that call.
        private RetainedInputRefinement? ReadRetainedInputRefinement(
            Expr.Match assignment,
            Expr.Match first,
            Expr.Match second,
            Expr.RecordUpdate update,
            Erlang.Pattern.Variable[] args,
            HashSet<string> names,
            out Expr.Call invoke
        )
        {
            invoke = null!;
            var match = assignment;
            Erlang.Pattern.Variable root;
            Erlang.Pattern.Tuple shape;
            if (assignment is
                {
                    Pattern: Erlang.Pattern.Variable name, Value: Expr.Match { Pattern: Erlang.Pattern.Tuple nested } inner
                })
            {
                root = name;
                match = inner;
                shape = nested;
            }
            else if (assignment.Pattern is AliasPattern alias && TryReadPatternAlias(alias, out var variable, out var pattern)
                && pattern is Erlang.Pattern.Tuple tuple)
            {
                root = variable;
                shape = tuple;
            }
            else
            {
                return null;
            }

            if (match.Value is not Expr.Call start || !HasTupleTag(shape, out var tag)
                || update is not
                {
                    Value: Expr.Variable origin,
                    Fields: [{ Index: var index, Value: Expr.Variable replaced }]
                } || update.Name != tag.Name || update.Arity != shape.Items.Count || update.Arity >= RecordUpdateArityLimit
                || index <= 0 || index >= update.Arity || origin.Name != root.Name
                || first is not
                {
                    Pattern: Erlang.Pattern.Variable projected, Value: Expr.Call { Arguments: [Expr.Variable immediate] } extract
                } || second is not
                {
                    Pattern: Erlang.Pattern.Variable combined, Value: Expr.Call
                    {
                        Arguments: [Expr.Tuple { Items: [.., Expr.Variable suffix] } packed, .., Expr.Variable last]
                    } merge
                } || merge.Arguments.Count >= FirstReservedXRegister || last.Name != projected.Name
                || replaced.Name != combined.Name || !BindOnce(
                    names,
                    root,
                    projected,
                    combined
                )
                || !TryResolveOrdinaryCallTarget(extract, out var extractModule)
                || !TryResolveOrdinaryCallTarget(merge, out var mergeModule))
            {
                return null;
            }

            var records = new List<(int Position, EventRecord Record)>();
            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 1; i < shape.Items.Count; i++)
            {
                if (IsEffectWildcard(shape.Items[i]))
                {
                    continue;
                }
                if (shape.Items[i] is Erlang.Pattern.Variable direct && BindOnce(names, direct))
                {
                    fields.Add(direct.Name, i);
                }
                else if (ReadEventRecord(shape.Items[i]) is { Alias: null } row && row.Fields.Keys.All(names.Add))
                {
                    records.Add((i, row));
                }
                else
                {
                    return null;
                }
            }
            if (records.Count != 2 || !records[1].Record.Fields.TryGetValue(immediate.Name, out int eager)
                || !fields.TryGetValue(suffix.Name, out int appended))
            {
                return null;
            }

            var saved = new List<int>();
            foreach (var item in packed.Items.SkipLast(1))
            {
                if (item is not Expr.Variable value)
                {
                    return null;
                }
                int parameter = Array.FindIndex(args, argument => argument.Name == value.Name);
                if (parameter <= 0 || saved.Contains(parameter))
                {
                    return null;
                }
                saved.Add(parameter);
            }
            if (saved.Count + 4 >= FirstReservedXRegister)
            {
                return null;
            }

            var sources = new List<(bool Nested, int Field)>();
            foreach (var item in merge.Arguments.Skip(1).SkipLast(1))
            {
                if (item is not Expr.Variable input)
                {
                    return null;
                }
                if (fields.TryGetValue(input.Name, out int outer))
                {
                    sources.Add((false, outer));
                }
                else if (records[0].Record.Fields.TryGetValue(input.Name, out int retained))
                {
                    sources.Add((true, retained));
                }
                else
                {
                    return null;
                }
            }

            invoke = start;

            return new(
                match,
                saved.ToArray(),
                (at, slot, failure) =>
            {
                SaveOutgoingX(0, slot);
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    tag,
                    update.Arity
                );
                var pending = records[0];
                EmitRangeProjection(0, pending.Position, 0);
                owner.EmitRecordTest(
                    failure,
                    YRegisterTag,
                    0,
                    pending.Record.Tag,
                    pending.Record.Count
                );
                var used = records[1];
                owner.EmitTuplePart(0, used.Position, 0);
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    used.Record.Tag,
                    used.Record.Count
                );
                owner.EmitTuplePart(0, eager, 0);
                at = EmitBranchCall(extract with
                {
                    Module = extractModule
                }, at);
                EmitOwnedRecordHeap(packed.Items.Count + 1, 1);
                EmitSavedRecordField(slot, appended, 1);
                owner.EmitTupleHeader(XRegisterTag, packed.Items.Count, 1);
                for (int i = 0; i < saved.Count; i++)
                {
                    owner.Operand(YRegisterTag, slot - 1 - i);
                }
                owner.Operand(XRegisterTag, 1);
                for (int i = 0; i < sources.Count; i++)
                {
                    var field = sources[i];
                    EmitSavedRecordField(field.Nested ? 0 : slot, field.Field, i + 2);
                }
                // Rotate the return value to the last argument while closing
                // the single cycle formed by the other staged projections.
                for (int i = 2; i < merge.Arguments.Count; i++)
                {
                    owner.Op(Swap, XRegisterTag, i);
                    owner.Operand(XRegisterTag, i - 1);
                }
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, merge.Arguments.Count - 1);
                owner.EmitSlotKills([0, .. Enumerable.Range(2, saved.Count)]);
                at = EmitBranchCall(merge with
                {
                    Module = mergeModule
                }, at);
                EmitOwnedRecordHeap(update.Arity + 1, 1);
                EmitOwnedRecordUpdate(
                    update.Arity,
                    YRegisterTag,
                    slot,
                    slot,
                    [(index, XRegisterTag, 0, null)],
                    targetTag: YRegisterTag
                );
                ReloadOutgoingY(slot, 0);

                return at;
            }
            );
        }
    }
}
