using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record JoinPiece(
            Expr.Binary Source,
            Term? Literal,
            Term[]? Cons,
            int? Slot
        );

        private static JoinPiece? ReadJoinLiteral(Expr.Binary node)
        {
            if (ReadSmallFormatPrefix(node.Left) is { } prefix)
            {
                return new(
                    node,
                    null,
                    prefix,
                    null
                );
            }

            return TryFoldSourceConstant(node.Left, out var value) ? new(
                node,
                value,
                null,
                null
            ) : null;
        }

        private BeamSourceLocation EmitJoinPieces(
            List<JoinPiece> pieces,
            BeamSourceLocation at,
            int original = 0,
            int retained = 0,
            bool tail = false
        )
        {
            int removed = original > 0 ? 1 : 0;
            Term[]? prefix = null;
            for (int i = pieces.Count - 1; i >= 0; --i)
            {
                var piece = pieces[i];
                if (piece.Cons is { } cons)
                {
                    prefix = cons;
                    continue;
                }
                if (prefix is not null)
                {
                    EmitAppendPrefixInX1(prefix);
                    prefix = null;
                }
                else
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                }
                if (piece.Slot is int slot)
                {
                    ReloadOutgoingY(slot - removed, 0);
                    if (!pieces.Take(i).Any(other => other.Slot == slot))
                    {
                        if (original > 0 && slot == removed)
                        {
                            int next = pieces.Take(i).Min(other => other.Slot) ?? original - retained;
                            EmitRangeTrim(next - removed, original - next);
                            removed = next;
                        }
                        else
                        {
                            owner.EmitSlotKills([slot - removed]);
                        }
                    }
                }
                else
                {
                    owner.EmitConstant(piece.Literal!, 0);
                }
                owner.EmitArithmeticLine(piece.Source.SourceLine, ref at);
                if (tail && i == 0)
                {
                    owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 2);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Append, 2));
                    owner.Operand(BeamWire.UnsignedTag, original - removed);
                }
                else
                {
                    EmitAppend();
                }
            }

            return at;
        }

        private bool TryReadColumnBounds(FunctionDefinition function, EventRecord record, out Dictionary<int, long?> bounds)
        {
            var values = new Dictionary<int, long?>();
            bounds = values;

            return HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, site) =>
            {
                if (site.Arguments[1] is not Expr.Variable argument
                    || caller.Clauses.FirstOrDefault(clause => HasUnshadowedInvocation(clause, site)) is not { Body: Expr.Sequence series })
                {
                    return false;
                }
                int current = Array.FindIndex(series.Items.ToArray(), item => ReferenceEquals(site, item));
                if (current <= 0 || series.Items.Take(current).OfType<Expr.Match>().FirstOrDefault(match => match.Pattern
                        is Erlang.Pattern.Variable binding && binding.Name == argument.Name) is not
                        {
                            Value: Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 1 } build
                        }
                    || !localFunctions.TryGetValue((build.Function, 1), out var source) || ReadAllocationLedger(source) is not { } result
                    || !result.Tag.Equals(record.Tag) || result.Rows.Length + 5 != record.Count)
                {
                    return false;
                }

                values[2] = null;
                values[3] = null;
                values[record.Count - 1] = null;
                for (int i = 0; i < result.Rows.Length; i++)
                {
                    long min = result.Rows[i].Lower;
                    values[4 + i] = values.TryGetValue(4 + i, out var previous) && previous.HasValue ? Math.Min(previous.Value, min) : min;
                }

                return true;
            }
            );
        }

        private sealed record JoinedField(
            Expr.Call Call,
            int Index,
            Expr.Binary? Sub,
            Integer? Offset,
            Integer? Floor,
            Term? Suffix,
            long? Lower
        );

        private JoinedField? ReadJoinedField(Expr.Call call, EventRecord record, Dictionary<int, long?>? bounds)
        {
            if (!TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }
            if (bounds is null && call.Arguments is [Expr.Variable field] && record.Fields.TryGetValue(field.Name, out int input))
            {
                return new(
                    call,
                    input,
                    null,
                    null,
                    null,
                    null,
                    null
                );
            }
            if (bounds is null || call.Arguments is not [Expr.Call
                {
                    Function: AutoImportNames.Max, Arguments: [
                    Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Variable source, Right: Expr.Literal { Value: Integer offset } } sub,
                    Expr.Literal { Value: Integer floor }]
                } maximum, var argument]
                || !owner.ResolvesErlangBif(maximum) || !TryFoldSourceConstant(argument, out var suffix)
                || !record.Fields.TryGetValue(source.Name, out int index) || !bounds.TryGetValue(index, out long? lower)
                || lower is long min && (min - offset.Value < long.MinValue || min - offset.Value > long.MaxValue))
            {
                return null;
            }

            return new(
                call,
                index,
                sub,
                offset,
                floor,
                suffix,
                lower
            );
        }

        private bool TryEmitJoinedFields(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable sink, var shape, Erlang.Pattern.Variable first, Erlang.Pattern.Variable last],
                    Body: var body
                }]
                || !DistinctBindings(sink, first, last) || ReadEventRecord(shape) is not { Alias: null } record
                || new[] { sink, first, last }.Any(v => record.Fields.ContainsKey(v.Name))
                || !HasProvenRecordInput(
                    function,
                    1,
                    record.Tag.Name,
                    record.Count
                ))
            {
                return false;
            }

            Expr.Call? output = null;
            Term? extra = null;
            Dictionary<int, long?>? bounds = null;
            if (body is Expr.Sequence
                {
                    Items: [Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: var source },
                    Expr.Call { Arguments: [Expr.Variable target, Expr.Variable value, var suffix] } write]
                })
            {
                if (!DistinctBindings(
                    sink,
                    first,
                    last,
                    binding
                ) || record.Fields.ContainsKey(binding.Name)
                    || target.Name != sink.Name || value.Name != binding.Name || !TryResolveOrdinaryCallTarget(write, out _)
                    || !TryFoldSourceConstant(suffix, out extra) || !TryReadColumnBounds(function, record, out bounds))
                {
                    return false;
                }
                body = source;
                output = write;
            }

            var fields = new List<JoinedField>();
            var pieces = new List<JoinPiece>();
            while (body is Expr.Binary { Operator: ErlangOperators.Append } join)
            {
                if (join.Left is Expr.Call call && ReadJoinedField(call, record, bounds) is { } field)
                {
                    pieces.Add(new(
                        join,
                        null,
                        null,
                        fields.Count
                    ));
                    fields.Add(field);
                }
                else if (join.Left is Expr.Variable modifier && modifier.Name == sink.Name && output is null)
                {
                    pieces.Add(new(
                        join,
                        null,
                        null,
                        -1
                    ));
                }
                else if (ReadJoinLiteral(join) is { } literal && (literal.Cons is null || pieces.Count > 0 && pieces[^1].Cons is null))
                {
                    pieces.Add(literal);
                }
                else
                {
                    return false;
                }
                body = join.Right;
            }
            int count = fields.Count;
            if (count < 3 || count + 2 >= FirstReservedXRegister || body is not Expr.Call end || !MatchesVariables(end.Arguments, first, last)
                || !TryResolveOrdinaryCallTarget(end, out _) || pieces[0].Literal is null)
            {
                return false;
            }
            int frame = count + 2;

            int Slot(int i) => i == -1 ? count + 1 : i == count - 1 ? count - 1 : i == count - 2 ? count
                : i == count - 3 ? count - 2 : count - 3 - i;
            for (int i = 0; i < pieces.Count; ++i)
            {
                if (pieces[i].Slot is int ordinal)
                {
                    pieces[i] = pieces[i] with { Slot = Slot(ordinal) };
                }
            }

            var at = location;
            for (int i = 0; i < count; ++i)
            {
                var field = fields[i];
                int input = i == 0 ? field.Sub is null ? 0 : 4 : 1;
                if (i == 0 && field.Sub is null)
                {
                    EmitBranchFrame(4, count - 2);
                }
                owner.EmitTuplePart(
                    i == 0 ? 1 : count,
                    field.Index,
                    input,
                    i == 0 ? XRegisterTag : YRegisterTag
                );
                if (field.Sub is { } op)
                {
                    owner.EmitArithmeticLine(op.SourceLine, ref at);
                    EmitCheckedArithmetic(ErlangOperators.Minus, input + 1);
                    owner.EmitTypedRegister(input, IntegerTypeBits, lower: field.Lower);
                    owner.LiteralOperand(field.Offset!);
                    owner.Operand(XRegisterTag, input);
                    if (i == 0)
                    {
                        EmitFrameAllocation(5, frame);
                        EmitFrameInitialization(0, count - 2);
                        for (int j = 3; j >= 0; --j)
                        {
                            SaveOutgoingX(j, frame - j - 1);
                        }
                    }
                    EmitBudgetMaximum(
                        input,
                        i == 0 ? 0 : 1,
                        field.Floor!,
                        true,
                        field.Lower is long lower ? (long)(lower - field.Offset!.Value) : null
                    );
                }
                if (i > 0)
                {
                    SaveOutgoingX(0, i == count - 1 ? count : count - 2 - i);
                    owner.MoveToX0(XRegisterTag, 1);
                }
                if (field.Suffix is { } constant)
                {
                    owner.EmitConstant(constant, 1);
                }
                at = EmitBranchCall(field.Call, at);
            }

            owner.Op(Swap, YRegisterTag, count - 1);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(count - 2, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                count - 2
            );
            EmitRangeTrim(1, frame - 1);
            at = EmitBranchCall(end, at);
            at = EmitJoinPieces(
                pieces,
                at,
                frame,
                output is null ? 0 : 1,
                output is null
            );
            if (output is not null)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(extra!, 2);
                ReloadOutgoingY(0, 0);
                EmitRetiredBranch(output, 1, at);
            }

            return true;
        }
    }
}
