using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ConditionalEffect(
            Expr.Case Decision,
            Expr.Call Probe,
            Term First,
            Term Second,
            Expr.Call Action,
            Term Value,
            Term Context,
            Term Extra,
            Expr Data,
            Term Success,
            Term Failure
        );

        private ConditionalEffect? ReadConditionalEffect(Expr expression)
        {
            if (expression is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Literal first, Expr.Literal second] } probe
                } decision || !ReadBooleanBranches(decision, out var yes, out var no)
                || yes is not Expr.Sequence { Items: [var item, Expr.Literal success] } || no is not Expr.Literal failure
                || DiscardedCall(item) is not { Arguments: [Expr.Literal value, var metadata, var extra, var data] } action
                || !TryResolveOrdinaryCallTarget(probe, out _) || !TryResolveOrdinaryCallTarget(action, out _)
                || !TryFoldSourceConstant(metadata, out var context) || !TryFoldSourceConstant(extra, out var options))
            {
                return null;
            }

            return new(
                decision,
                probe,
                first.Value,
                second.Value,
                action,
                value.Value,
                context,
                options,
                data,
                success.Value,
                failure.Value
            );
        }

        private BeamSourceLocation EmitEffectProbe(ConditionalEffect effect, BeamSourceLocation previous)
        {
            owner.EmitConstant(effect.Second, 1);
            owner.EmitConstant(effect.First, 0);

            return EmitBranchCall(effect.Probe, previous);
        }

        private bool TryEmitConditionalEffects(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitDeferredTrace(function),
                2 => TryEmitNotificationRows(function),
                _ => false
            };
        }

        private bool TryEmitDeferredTrace(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Try
                    {
                        Body: Expr.Call { Arguments: [Expr.Literal module, Expr.Literal name, Expr.Variable data] } invoke,
                        Clauses: [], After: null, Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Variable kind, Erlang.Pattern.Variable reason, Erlang.Pattern.Variable trace]
                                }], Body: var recovery
                            }]
                    }
                }]
                || !DistinctBindings(
                    input,
                    kind,
                    reason,
                    trace
                ) || input.Name != data.Name
                || !TryResolveOrdinaryCallTarget(invoke, out _)
                || ReadConditionalEffect(recovery) is not
                {
                    Data: Expr.List
                    {
                        Tail: null, Items: [Expr.List
                        {
                            Tail: null, Items: [var fixedPart, Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable original] },
                                Expr.Tuple { Items: [Expr.Literal detail, Expr.Tuple failure] }]
                        }]
                    }
                } effect
                || original.Name != input.Name || !MatchesVariables(
                    failure.Items,
                    kind,
                    reason,
                    trace
                )
                || !TryFoldSourceConstant(fixedPart, out var prefix))
            {
                return false;
            }

            int handler = Label();
            int enabled = Label();
            int disabled = Label();
            int invalid = Label();
            EmitFrameAllocation(1, 4);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(0, 2);
            owner.Op(TryEnter, YRegisterTag, 3);
            owner.Operand(LabelTag, handler);
            owner.EmitConstant(name.Value, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitConstant(module.Value, 0);
            var at = EmitBranchCall(invoke, location);
            owner.Op(TryEnd, YRegisterTag, 3);
            owner.EmitFrameReturn(4);

            // The probe uses only constants, so keep the raw trace in the
            // vacated handler slot until the only branch that observes it.
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 3);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(2, 3);
            EmitEffectProbe(effect, at);
            EmitBooleanSelector(enabled, disabled, invalid);
            ReloadOutgoingY(3, 0);
            owner.instructions.WriteByte(BuildStacktrace);
            EmitOwnedRecordHeap(18, 1);
            owner.EmitTagMatchTuple(
                0,
                (YRegisterTag, 0),
                (YRegisterTag, 1),
                (XRegisterTag, 0)
            );
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.LiteralOperand(detail.Value);
            owner.Operand(XRegisterTag, 0);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                0
            );
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(tag.Value);
            owner.Operand(YRegisterTag, 2);
            EmitFormatCons(
                XRegisterTag,
                1,
                XRegisterTag,
                0,
                0
            );
            owner.instructions.WriteByte(PutList);
            owner.LiteralOperand(prefix);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                3
            );
            owner.EmitConstant(effect.Context, 1);
            owner.EmitConstant(effect.Extra, 2);
            EmitRangeTrim(4, 0);
            owner.EmitConstant(effect.Value, 0);
            owner.EmitLine(CallLocation(effect.Action, location));
            Call(effect.Action.Module, effect.Action.Function, effect.Action.Arguments.Count);
            owner.EmitConstant(effect.Success, 0);
            owner.EmitFrameReturn(0);
            Mark(disabled);
            owner.EmitConstant(effect.Failure, 0);
            owner.EmitFrameReturn(4);
            EmitBooleanCaseFailure(invalid, null);

            return true;
        }

        private sealed record EntryTransition(
            int Field,
            Term Expected,
            Expr.Call Action,
            Term Key,
            Term? Value
        );

        private sealed record NotificationRow(
            Atom Tag,
            int Size,
            ConditionalEffect Effect,
            List<EntryTransition> Changes,
            Term Message,
            Term? Prefix
        );

        private NotificationRow? ReadNotificationRow(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [var selector, Erlang.Pattern.Variable state],
                    Body: Expr.Sequence { Items: [.., var operation, Expr.Variable result] } sequence
                }
                || IsWildcard(state) || state.Name != result.Name || sequence.Items.Count > 3
                || ReadConditionalEffect(operation) is not { } effect)
            {
                return null;
            }

            if (selector is Erlang.Pattern.Literal { Value: Atom literal } && sequence.Items.Count == 2
                && TryFoldSourceConstant(effect.Data, out var closed))
            {
                return new(
                    literal,
                    0,
                    effect,
                    [],
                    closed,
                    null
                );
            }

            if (selector is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple
                || tuple.Items.Count < 2 || tuple.Items.Skip(1).Any(item => item is not Erlang.Pattern.Variable)
                || effect.Data is not Expr.List
                {
                    Tail: null, Items: [var text, Expr.List { Tail: null, Items: [var first, ..] } args]
                }
                || !TryFoldSourceConstant(text, out var message) || !TryFoldSourceConstant(first, out var prefix))
            {
                return null;
            }

            var fields = tuple.Items.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([state, .. fields]) || !MatchesVariables(args.Items.Skip(1).ToArray(), fields))
            {
                return null;
            }

            var changes = new List<EntryTransition>();
            if (sequence.Items.Count == 3)
            {
                if (sequence.Items[0] is not Expr.Match
                    {
                        Pattern: var discarded, Value: Expr.If
                        {
                            Clauses: [.., { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Literal }]
                        } decision
                    }
                    || !IsWildcard(discarded) || decision.Clauses.Count < 2)
                {
                    return null;
                }

                foreach (var branch in decision.Clauses.SkipLast(1))
                {
                    if (branch is not
                        {
                            Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable field, Right: Expr.Literal expected },
                            Body: Expr.Call { Arguments: [Expr.Literal key, var value] } action
                        }
                        || !SupportsFixedEffect(action))
                    {
                        return null;
                    }

                    int index = Array.FindIndex(fields, item => item.Name == field.Name);
                    if (index < 0)
                    {
                        return null;
                    }

                    Term? constant = null;
                    if (value is Expr.Literal term)
                    {
                        constant = term.Value;
                    }
                    else if (value is not Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self || !owner.ResolvesErlangBif(self))
                    {
                        return null;
                    }

                    changes.Add(new(
                        fields.Length - 1 - index,
                        expected.Value,
                        action,
                        key.Value,
                        constant
                    ));
                }
            }

            return new(
                tag,
                tuple.Items.Count,
                effect,
                changes,
                message,
                prefix
            );
        }

        private bool TryEmitNotificationRows(FunctionDefinition function)
        {
            if (function.Clauses.Count < 4 || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable, Erlang.Pattern.Variable state],
                    Body: Expr.Variable result
                } other
                || !HasUnconditionalParameters(other) || IsWildcard(state) || state.Name != result.Name)
            {
                return false;
            }

            var plans = new SortedDictionary<int, NotificationRow>();
            foreach (var branch in function.Clauses.SkipLast(1))
            {
                if (ReadNotificationRow(branch) is not { } row || !plans.TryAdd(row.Size, row))
                {
                    return false;
                }
            }

            if (!plans.ContainsKey(0))
            {
                return false;
            }

            var rows = plans.Values.Reverse().Select(row =>
            {
                int entry = Label();
                var transitions = row.Changes.Select(_ => Label()).ToArray();

                return (Row: row, Entry: entry, Changes: transitions, Yes: Label(), No: Label());
            }).ToArray();
            int fallback = Label();
            int[] failures = rows.Select(_ => Label()).ToArray();
            owner.EmitTupleArityDispatch(fallback, rows.Reverse().Skip(1).Select(item => (item.Row.Size, item.Entry)).ToArray(),
                typeFailure: rows[^1].Entry);
            for (int index = 0; index < rows.Length; index++)
            {
                var item = rows[index];
                var row = item.Row;
                int saved = Math.Max(0, row.Size - 1);
                int slots = saved + 1;
                Mark(item.Entry);
                if (row.Size == 0)
                {
                    owner.EmitAtomTest(0, row.Tag.Name, fallback);
                    EmitFrameAllocation(2, 1);
                    SaveOutgoingX(1, 0);
                }
                else
                {
                    owner.EmitTuplePart(0, 0, 2);
                    if (saved == 1)
                    {
                        owner.EmitTuplePart(0, 1, 0);
                    }

                    owner.EmitAtomTest(2, row.Tag.Name, fallback);
                    EmitFrameAllocation(2, slots);
                    if (saved == 1)
                    {
                        SaveOutgoingX(0, 0);
                        SaveOutgoingX(1, 1);
                    }
                    else
                    {
                        SaveOutgoingX(1, saved);
                        for (int field = 1; field <= saved; field++)
                        {
                            SaveRequestField(0, field, saved - field);
                        }
                    }
                }

                var at = location;
                for (int change = 0; change < row.Changes.Count; change++)
                {
                    var transition = row.Changes[change];
                    owner.Op(ExactEqualTest, LabelTag, item.Changes[change]);
                    owner.Operand(YRegisterTag, transition.Field);
                    owner.LiteralOperand(transition.Expected);
                    if (transition.Value is { } literal)
                    {
                        owner.EmitConstant(literal, 1);
                    }
                    else
                    {
                        owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Self, 0));
                        owner.Operand(XRegisterTag, 1);
                    }

                    owner.EmitConstant(transition.Key, 0);
                    at = EmitBranchCall(transition.Action, at);
                    if (change + 1 < row.Changes.Count)
                    {
                        JumpTo(item.Changes[^1]);
                    }

                    Mark(item.Changes[change]);
                }

                at = EmitEffectProbe(row.Effect, at);
                EmitBooleanSelector(item.Yes, item.No, failures[index]);
                if (row.Prefix is { } prefix)
                {
                    EmitOwnedRecordHeap(2 * (saved + 3), 0);
                    for (int field = 0; field < saved; field++)
                    {
                        EmitFormatCons(
                            YRegisterTag,
                            field,
                            field == 0 ? null : XRegisterTag,
                            0,
                            0
                        );
                    }

                    owner.instructions.WriteByte(PutList);
                    owner.LiteralOperand(prefix);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                    EmitFormatCons(
                        XRegisterTag,
                        0,
                        null,
                        0,
                        0
                    );
                    owner.instructions.WriteByte(PutList);
                    owner.LiteralOperand(row.Message);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 3);
                    owner.EmitConstant(row.Effect.Context, 1);
                    owner.EmitConstant(row.Effect.Extra, 2);
                    EmitFrameInitialization(0, saved);
                }
                else
                {
                    owner.EmitConstant(row.Effect.Extra, 2);
                    owner.EmitConstant(row.Effect.Context, 1);
                    owner.EmitConstant(row.Message, 3);
                }

                owner.EmitConstant(row.Effect.Value, 0);
                EmitBranchCall(row.Effect.Action, at);
                Mark(item.No);
                ReloadOutgoingY(saved, 0);
                owner.EmitFrameReturn(slots);
            }

            Mark(fallback);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            for (int index = 0; index < failures.Length; index++)
            {
                var effect = rows[index].Row.Effect;
                EmitBooleanCaseFailure(failures[index], CaseSourceLocation(effect.Decision) ?? CallLocation(effect.Probe, location));
            }

            return true;
        }
    }
}
