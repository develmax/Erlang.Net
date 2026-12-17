using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record OutputRecipe(
            Expr.Call Call,
            List<JoinPiece> Joins,
            Expr.Call[] Inputs,
            Expr.RecordAccess? Field,
            string[] Columns
        );

        private OutputRecipe? ReadOutputRecipe(
            Expr body,
            Erlang.Pattern.Variable sink,
            Erlang.Pattern.Variable flag,
            Erlang.Pattern.Variable mode,
            Expr.RecordAccess? context = null
        )
        {
            if (body is not Expr.Call { Arguments: [Expr.Variable target, var format, Expr.List { Tail: null } values] } call
                || sink.Name != target.Name || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }

            var joins = new List<JoinPiece>();
            var inputs = new List<Expr.Call>();
            while (format is Expr.Binary { Operator: ErlangOperators.Append } join)
            {
                if (join.Left is Expr.Call input)
                {
                    joins.Add(new(
                        join,
                        null,
                        null,
                        inputs.Count
                    ));
                    inputs.Add(input);
                }
                else if (ReadJoinLiteral(join) is { Literal: { } } part)
                {
                    joins.Add(part);
                }
                else
                {
                    return null;
                }
                format = join.Right;
            }
            if (format is not Expr.Call end)
            {
                return null;
            }
            inputs.Add(end);
            if (inputs.Any(item => !TryResolveOrdinaryCallTarget(item, out _) || !MatchesVariables(item.Arguments, flag, mode)))
            {
                return null;
            }
            if (context is null)
            {
                return values.Items.Count == 0 ? new(
                    call,
                    joins,
                    inputs.ToArray(),
                    null,
                    []
                ) : null;
            }
            if (values.Items is not [Expr.RecordAccess read, Expr.Variable, ..] || !SameFieldOwner(read, context)
                || values.Items.Skip(1).Any(item => item is not Expr.Variable))
            {
                return null;
            }

            return new(
                call,
                joins,
                inputs.ToArray(),
                read,
                values.Items.Skip(1).Cast<Expr.Variable>().Select(v => v.Name).ToArray()
            );
        }

        private sealed record SelectedOutput(Atom Key, OutputRecipe Selected, OutputRecipe Default);

        private SelectedOutput? ReadSelectedOutput(
            Expr.Case decision,
            Erlang.Pattern.Variable sink,
            Erlang.Pattern.Variable flag,
            Erlang.Pattern.Variable mode
        )
        {
            if (decision is not
                {
                    Value: Expr.Tuple pair, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Erlang.Pattern.Literal { Value: Atom key }]
                        }], Body: var first
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, var any]
                        }], Body: var second
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }, var unused]
                        }], Body: var third
                    }]
                }
                || !MatchesVariables(pair.Items, flag, mode) || !IsWildcard(any) || !IsWildcard(unused) || !TryFoldSourceConstant(third, out _)
                || ReadOutputRecipe(
                    first,
                    sink,
                    flag,
                    mode
                ) is not { Inputs.Length: 2 } selected
                || ReadOutputRecipe(
                    second,
                    sink,
                    flag,
                    mode
                ) is not { Inputs.Length: 2 } fallback)
            {
                return null;
            }

            return new(key, selected, fallback);
        }

        private bool TryEmitGroupedOutput(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable device, Erlang.Pattern.Variable data, Erlang.Pattern.Variable previous,
                        Erlang.Pattern.Variable settings], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Tuple tuple, Value: Expr.Call load } loadMatch,
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable projection, Value: Expr.Call
                                {
                                    Arguments: [
                                Expr.RecordAccess { Value: Expr.Variable input } read]
                                } calculate
                            },
                            Expr.Match { Pattern: Erlang.Pattern.Variable enabled, Value: Expr.Call { Arguments: [Expr.Literal key, Expr.Call options] } query },
                            Expr.Match { Pattern: Erlang.Pattern.Variable current, Value: Expr.RecordAccess { Value: Expr.Variable config } context },
                            Expr.Case { Value: Expr.Variable check } initial, Expr.Call first,
                            Expr.Case
                            {
                                Value: Expr.RecordAccess select, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: var simple },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable payload], Body: Expr.Sequence
                                    {
                                        Items: [
                                    Expr.Match
                                        {
                                            Pattern: Erlang.Pattern.List { Tail: null } fields, Value: Expr.Call
                                            {
                                                Arguments: [Expr.Variable source, var seed]
                                            } fetch
                                        } fetchMatch, var extended]
                                    }
                                }]
                            },
                            var separate, .., Expr.Call
                            {
                                Arguments: [Expr.Variable output, Expr.RecordAccess again, Expr.Call modifier,
                                Expr.Variable widths, Expr.Variable active, Expr.Variable state]
                            } print,
                            Expr.Call last, Expr.Case finish, Expr.Variable returned]
                        } series
                }]
                || tuple.Items.Count < 2 || fields.Items.Count < 2 || tuple.Items.Concat(fields.Items).Any(item => item is not Erlang.Pattern.Variable)
                || !DistinctBindings([device, data, previous, settings, projection, enabled, current, payload,
                    .. tuple.Items.Concat(fields.Items).Cast<Erlang.Pattern.Variable>()])
                || input.Name != data.Name || config.Name != settings.Name || !SameFieldOwner(read, select) || !SameFieldOwner(read, again)
                || check.Name != enabled.Name || source.Name != payload.Name || returned.Name != data.Name || output.Name != device.Name
                || widths.Name != projection.Name || active.Name != enabled.Name || state.Name != current.Name
                || !MatchesVariables(load.Arguments, data, previous) || !MatchesVariables(options.Arguments, device)
                || !MatchesVariables(modifier.Arguments, device) || !TryFoldSourceConstant(seed, out var argument)
                || !ReadBooleanBranches(initial, out var yes, out var no)
                || ReadOutputRecipe(
                    yes,
                    device,
                    enabled,
                    current
                ) is not { Inputs.Length: 1 } positive
                || ReadOutputRecipe(
                    no,
                    device,
                    enabled,
                    current
                ) is not { Inputs.Length: 1 } negative
                || ReadOutputRecipe(
                    separate,
                    device,
                    enabled,
                    current
                ) is not { Inputs.Length: 1 } spacer
                || ReadOutputRecipe(
                    simple,
                    device,
                    enabled,
                    current,
                    context
                ) is not { } ordinary
                || ReadOutputRecipe(
                    extended,
                    device,
                    enabled,
                    current,
                    context
                ) is not { } detail
                || ReadSelectedOutput(
                    finish,
                    device,
                    enabled,
                    current
                ) is not { } final
                || new[] { load, calculate, query, options, fetch, modifier, print }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            var forwarded = series.Items.Skip(8).SkipLast(4).ToArray();
            if (forwarded.Prepend(first).Append(last).Any(item => item is not Expr.Call call || !TryResolveOrdinaryCallTarget(call, out _)
                || !MatchesVariables(
                    call.Arguments,
                    device,
                    projection,
                    enabled,
                    current
                )))
            {
                return false;
            }
            var names = tuple.Items.Cast<Erlang.Pattern.Variable>().Select(v => v.Name).ToArray();
            var additional = fields.Items.Cast<Erlang.Pattern.Variable>().Select(v => v.Name).ToArray();
            if (ordinary.Columns.Any(name => !names.Contains(name)) || detail.Columns.Length < 2 || detail.Columns[^1] != additional[^1]
                || detail.Columns.SkipLast(1).Any(name => !names.Contains(name) && !additional.SkipLast(1).Contains(name)))
            {
                return false;
            }

            int scratch = Math.Max(ordinary.Inputs.Length - 1, additional.Length + detail.Inputs.Length - 1);
            int mode = scratch + names.Length - 1;
            int flag = mode + 1;
            int measured = mode + 2;
            int tupleSlot = mode + 3;
            int configSlot = mode + 4;
            int original = mode + 5;
            int sink = mode + 6;
            int frame = sink + 1;
            if (frame >= FirstReservedXRegister)
            {
                return false;
            }
            int enabledPath = Label();
            int disabledPath = Label();
            int join = Label();
            int extra = Label();
            int common = Label();
            int fallback = Label();
            int done = Label();
            int listError = Label();
            int invalid = Label();
            int badContext = Label();
            int badData = Label();
            int badMatch = Label();
            var trueValue = Term.A(ErlangBooleanAtoms.True);
            var falseValue = Term.A(ErlangBooleanAtoms.False);
            EmitFrameAllocation(4, frame);
            EmitFrameInitialization(0, configSlot);
            SaveOutgoingX(3, configSlot);
            SaveOutgoingX(1, original);
            SaveOutgoingX(0, sink);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(load, location);
            SaveOutgoingX(0, tupleSlot);
            owner.EmitTupleCheck(0, names.Length, badMatch);
            owner.EmitRecordTest(
                badData,
                YRegisterTag,
                original,
                Term.A(read.Name),
                read.Arity
            );
            owner.EmitTuplePart(
                original,
                read.Index,
                0,
                YRegisterTag
            );
            at = EmitBranchCall(calculate, at);
            SaveOutgoingX(0, measured);
            ReloadOutgoingY(sink, 0);
            at = EmitBranchCall(options, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(key.Value, 0);
            at = EmitBranchCall(query, at);
            SaveOutgoingX(0, flag);
            owner.EmitRecordTest(
                badContext,
                YRegisterTag,
                configSlot,
                Term.A(context.Name),
                context.Arity
            );
            EmitSavedTupleField(
                YRegisterTag,
                configSlot,
                context.Index,
                mode
            );
            owner.EmitMembershipSelect(0, invalid, [((Term)falseValue, disabledPath), ((Term)trueValue, enabledPath)]);
            Mark(enabledPath);
            WriteSingle(positive, at);
            JumpTo(join);
            Mark(disabledPath);
            WriteSingle(negative, at);
            Mark(join);
            at = Forward(first, location);
            owner.EmitTuplePart(
                original,
                select.Index,
                0,
                YRegisterTag
            );
            var slots = new Dictionary<string, int>();
            for (int i = 0; i < names.Length; ++i)
            {
                int destination = i == names.Length - 1 ? tupleSlot : mode - i - 1;
                slots.Add(names[i], destination);
                EmitSavedTupleField(
                    YRegisterTag,
                    tupleSlot,
                    i,
                    destination
                );
            }
            owner.EmitAtomTest(0, missing.Name, extra);
            WriteColumns(
                ordinary,
                scratch,
                at,
                false
            );
            JumpTo(common);
            Mark(extra);
            owner.EmitConstant(argument, 1);
            at = EmitBranchCall(fetch, at);
            int tail = scratch - additional.Length;
            for (int i = 0; i < additional.Length - 1; i++)
            {
                int from = i == 0 ? 0 : 1;
                int slot = scratch - i - 1;
                slots.Add(additional[i], slot);
                owner.EmitNonemptyList(from, listError);
                bool keep = i == additional.Length - 2;
                owner.EmitListParts(
                    from,
                    YRegisterTag,
                    slot,
                    keep ? YRegisterTag : XRegisterTag,
                    keep ? tail : 1
                );
            }
            slots.Add(additional[^1], tail);
            owner.Op(IsNonemptyList, LabelTag, listError);
            owner.Operand(YRegisterTag, tail);
            owner.Op(GetTail, YRegisterTag, tail);
            owner.Operand(XRegisterTag, 1);
            owner.EmitNilTest(XRegisterTag, 1, listError);
            WriteColumns(
                detail,
                tail,
                at,
                true
            );
            Mark(common);
            at = WriteSingle(spacer, location, true);
            foreach (var call in forwarded.Cast<Expr.Call>())
            {
                at = Forward(call, at);
            }
            ReloadOutgoingY(sink, 0);
            at = EmitBranchCall(modifier, at);
            owner.EmitTuplePart(
                original,
                again.Index,
                1,
                YRegisterTag
            );
            ReloadOutgoingY(flag, 4);
            ReloadOutgoingY(measured, 3);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(mode, 5);
            ReloadOutgoingY(sink, 0);
            at = EmitBranchCall(print, at);
            at = Forward(last, at, true);
            TestSaved(flag, trueValue, done);
            TestSaved(mode, final.Key, fallback);
            WriteSelected(final.Selected, final.Key);
            JumpTo(done);
            Mark(fallback);
            WriteSelected(final.Default, null);
            Mark(done);
            ReloadOutgoingY(original, 0);
            owner.EmitFrameReturn(frame);
            EmitBinaryDetailBadMatch(listError, fetchMatch, fetch);
            Mark(invalid);
            if (CaseSourceLocation(initial) is { } line)
            {
                owner.EmitLine(line);
            }
            owner.Op(CaseEnd, XRegisterTag, 0);
            InvalidRecord(badContext, context, configSlot);
            InvalidRecord(badData, read, original);
            EmitBinaryDetailBadMatch(badMatch, loadMatch, load);

            return true;

            void InvalidRecord(int label, Expr.RecordAccess field, int slot)
            {
                Mark(label);
                owner.EmitLine(field.SourceLine == 0 ? location : new(field.PreprocessorFile ?? location.File, field.SourceLine));
                owner.Op(BadRecord, YRegisterTag, slot);
            }

            void TestSaved(int slot, Atom value, int miss)
            {
                owner.Op(ExactEqualTest, LabelTag, miss);
                owner.Operand(YRegisterTag, slot);
                owner.LiteralOperand(value);
            }

            BeamSourceLocation Forward(Expr.Call call, BeamSourceLocation line, bool retire = false)
            {
                ReloadOutgoingY(mode, 3);
                ReloadOutgoingY(flag, 2);
                ReloadOutgoingY(measured, 1);
                if (retire)
                {
                    owner.EmitSlotKills([measured]);
                }
                ReloadOutgoingY(sink, 0);

                return EmitBranchCall(call, line);
            }

            BeamSourceLocation Finish(OutputRecipe recipe, BeamSourceLocation line, bool retire = false)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(Nil.Value, 2);
                ReloadOutgoingY(sink, 0);
                if (retire)
                {
                    owner.EmitSlotKills([sink]);
                }

                return EmitBranchCall(recipe.Call, line);
            }

            BeamSourceLocation WriteSingle(OutputRecipe recipe, BeamSourceLocation line, bool restore = false)
            {
                ReloadOutgoingY(mode, 1);
                if (restore)
                {
                    ReloadOutgoingY(flag, 0);
                }
                line = EmitBranchCall(recipe.Inputs[0], line);
                line = EmitJoinPieces(recipe.Joins, line);

                return Finish(recipe, line);
            }

            void WriteSelected(OutputRecipe recipe, Atom? constant)
            {
                if (constant is null)
                {
                    ReloadOutgoingY(mode, 1);
                    owner.EmitSlotKills([flag]);
                }
                else
                {
                    owner.EmitConstant(constant, 1);
                    owner.EmitSlotKills([mode, flag]);
                }
                owner.EmitConstant(trueValue, 0);
                var line = EmitBranchCall(recipe.Inputs[0], at);
                SaveOutgoingX(0, configSlot);
                if (constant is null)
                {
                    ReloadOutgoingY(mode, 1);
                    owner.EmitSlotKills([mode]);
                }
                else
                {
                    owner.EmitConstant(constant, 1);
                }
                owner.EmitConstant(trueValue, 0);
                line = EmitBranchCall(recipe.Inputs[1], line);
                line = EmitJoinPieces(recipe.Joins.Select(piece => piece.Slot is null ? piece : piece with { Slot = configSlot }).ToList(), line);
                Finish(recipe, line, true);
            }

            void WriteColumns(
                OutputRecipe recipe,
                int top,
                BeamSourceLocation line,
                bool hasTail
            )
            {
                for (int i = 0; i < recipe.Inputs.Length; i++)
                {
                    if (i == 0)
                    {
                        ReloadOutgoingY(mode, 1);
                        ReloadOutgoingY(flag, 0);
                    }
                    else
                    {
                        ReloadOutgoingY(flag, 2);
                        SaveOutgoingX(0, top - i);
                        ReloadOutgoingY(mode, 1);
                        owner.MoveToX0(XRegisterTag, 2);
                    }
                    line = EmitBranchCall(recipe.Inputs[i], line);
                }
                var pieces = recipe.Joins.Select(piece => piece.Slot is int ordinal ? piece with { Slot = top - ordinal - 1 } : piece).ToList();
                line = EmitJoinPieces(pieces, line);
                int materialized = recipe.Columns.Length - (hasTail ? 1 : 0);
                EmitOwnedRecordHeap((materialized + 1) * ConsHeapWords, 1);
                owner.EmitTuplePart(
                    configSlot,
                    recipe.Field!.Index,
                    1,
                    YRegisterTag
                );
                if (hasTail)
                {
                    owner.Op(PutList, YRegisterTag, slots[recipe.Columns[materialized - 1]]);
                    owner.Operand(YRegisterTag, top);
                    owner.Operand(XRegisterTag, 2);
                }
                for (int i = materialized - (hasTail ? 2 : 1); i >= 0; i--)
                {
                    EmitBranchCons(() => owner.Operand(YRegisterTag, slots[recipe.Columns[i]]), i == materialized - 1 ? null : 2, 2);
                }
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 2, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitSlotKills([.. Enumerable.Range(top, mode - top), tupleSlot, configSlot]);
                ReloadOutgoingY(sink, 0);
                EmitBranchCall(recipe.Call, line);
            }
        }
    }
}
