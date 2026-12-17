using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MeasuredRecordSource(
            Erlang.Pattern.Variable State,
            int Key,
            Atom Kind,
            Expr.RecordAccess Limit,
            Erlang.Pattern.Variable Width,
            Expr.Call Operation,
            int Argument,
            Expr.Case Choice,
            Expr.Call? Measure,
            Erlang.Pattern.Variable? Size,
            HashSet<string> Names
        )
        {
            internal bool Projects(Expr.RecordAccess field) =>
                SameRecord(Limit, field) && ReadsField(field, State);

            internal bool FromCall => Measure is null;
        }

        private MeasuredRecordSource? ReadMeasuredRecordSource(Clause row)
        {
            if (row.Patterns is not [.., AliasPattern alias] || row.Patterns.Count > 2
                || !TryReadPatternAlias(alias, out var state, out var pattern) || IsWildcard(state)
                || pattern is not Erlang.Pattern.Tuple tuple || !ReadOnlyField(tuple, out int field, out var tag)
                || tuple.Items[field] is not Erlang.Pattern.Literal { Value: Atom kind }
                || row.Body is not Expr.Sequence
                {
                    Items: [
                    .., Expr.Match { Pattern: Erlang.Pattern.Variable width, Value: Expr.RecordAccess limit },
                    Expr.Case { Value: Expr.Call { Arguments: [Expr.RecordAccess argument, Expr.Variable data] } call } choice
                ]
                } body
                || !ReadsField(limit, state) || limit.Name != tag.Name || limit.Arity != tuple.Items.Count
                || !ReadsField(argument, state) || !SameRecord(limit, argument) || !TryResolveOrdinaryCallTarget(call, out var module))
            {
                return null;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(names, state, width))
            {
                return null;
            }

            Expr.Call? measure = null;
            Erlang.Pattern.Variable? size = null;
            if (row.Patterns.Count == 2)
            {
                if (row.Patterns[0] is not Erlang.Pattern.Variable input || row.Guard is not { } guard
                    || !IsDirectStateBif(guard, AutoImportNames.IsBinary, input.Name)
                    || body.Items is not [Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: Expr.Call compute }, _, _]
                    || !IsDirectStateBif(compute, AutoImportNames.ByteSize, input.Name) || data.Name != input.Name
                    || !BindOnce(names, input, binding) || choice.Clauses.Count != 3)
                {
                    return null;
                }
                measure = compute;
                size = binding;
            }
            else if (row.Guard is not null || body.Items.Count != 2 || data.Name != width.Name || choice.Clauses.Count != 4)
            {
                return null;
            }

            return new(
                state,
                field,
                kind,
                limit,
                width,
                call with { Module = module },
                argument.Index,
                choice,
                measure,
                size,
                names
            );
        }

        private sealed record MeasuredFieldEffect(Expr.Call Call, int Position);

        private MeasuredFieldEffect? ReadMeasuredEffect(MeasuredRecordSource source, Expr expression)
        {
            if (DiscardedCall(expression) is not { Arguments: [Expr.RecordAccess field] } call
                || !source.Projects(field) || !TryResolveOrdinaryCallTarget(call, out var module))
            {
                return null;
            }

            return new(call with { Module = module }, field.Index);
        }

        private sealed record MeasuredResult(
            Atom Key,
            Expr.Call? GuardSize,
            Expr.Call? BodySize,
            Expr.Binary Add,
            int Prior,
            Term Result,
            int Updated,
            MeasuredFieldEffect? Effect
        );

        private MeasuredResult? ReadMeasuredRow(MeasuredRecordSource source, Clause row, bool full)
        {
            var bound = new HashSet<string>(source.Names, StringComparer.Ordinal);
            if (row is not { Patterns: [var pattern], Guard: { } guard, Body: Expr.Sequence body }
                || body.Items.Count != (full ? 2 : 3)
                || body.Items[^2] is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable result,
                    Value: Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.RecordAccess prior } update
                }
                || body.Items[^1] is not Expr.Tuple { Items: [Expr.Literal tag, .., var final] } returned
                || !source.Projects(prior) || !BindOnce(bound, result))
            {
                return null;
            }

            Expr.Call? guardSize = null;
            Expr.Call? bodySize = null;
            Atom key;
            if (source.FromCall)
            {
                if (pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable payload] }
                    || !BindOnce(bound, payload)
                    || guard is not Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var binary, Right: Expr.Binary compare }
                    || !IsDirectStateBif(binary, AutoImportNames.IsBinary, payload.Name)
                    || compare.Left is not Expr.Call check || !IsDirectStateBif(check, AutoImportNames.ByteSize, payload.Name)
                    || update.Right is not Expr.Call read || !IsDirectStateBif(read, AutoImportNames.ByteSize, payload.Name)
                    || returned.Items is not [_, Expr.Variable item, _] || item.Name != payload.Name)
                {
                    return null;
                }
                guard = compare;
                key = success;
                guardSize = check;
                bodySize = read;
            }
            else
            {
                if (pattern is not Erlang.Pattern.Literal { Value: Atom success } || returned.Items.Count != 2
                    || guard is not Expr.Binary { Left: Expr.Variable actual } || actual.Name != source.Size?.Name
                    || update.Right is not Expr.Variable increment || increment.Name != source.Size?.Name)
                {
                    return null;
                }
                key = success;
            }

            if (guard is not Expr.Binary { Right: Expr.Variable limit } test || limit.Name != source.Width.Name
                || test.Operator != (full ? ErlangOperators.ExactEqual : ErlangOperators.Less))
            {
                return null;
            }

            int index = -1;
            MeasuredFieldEffect? close = null;
            if (full)
            {
                if (final is not Expr.RecordUpdate { Fields: [{ Value: Expr.Variable changed }] } replacement
                    || changed.Name != result.Name || !ReplacesRecordField(replacement, source.Limit, out index))
                {
                    return null;
                }
            }
            else if (final is not Expr.Variable value || value.Name != result.Name || (close = ReadMeasuredEffect(source, body.Items[0])) is null)
            {
                return null;
            }

            return new(
                key,
                guardSize,
                bodySize,
                update,
                prior.Index,
                tag.Value,
                index,
                close
            );
        }

        private sealed record MeasuredFailure(
            Atom Key,
            MeasuredFieldEffect[] Effects,
            Atom Tag,
            Expr.Call Format
        );

        private MeasuredFailure? ReadMeasuredFailure(MeasuredRecordSource source)
        {
            if (source.Choice.Clauses[^1] is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable payload] }],
                    Body: Expr.Sequence { Items: [_, .., Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Call format] }] } body
                }
                || !BindOnce(new(source.Names, StringComparer.Ordinal), payload) || !MatchesVariables(format.Arguments, payload)
                || !TryResolveOrdinaryCallTarget(format, out var module))
            {
                return null;
            }

            var effects = new List<MeasuredFieldEffect>();
            foreach (var item in body.Items.SkipLast(1))
            {
                if (ReadMeasuredEffect(source, item) is not { } action)
                {
                    return null;
                }
                effects.Add(action);
            }

            return new(
                key,
                effects.ToArray(),
                tag,
                format with { Module = module }
            );
        }

        private Action<int>? ReadMeasuredTerminal(MeasuredRecordSource source)
        {
            if (source.Choice.Clauses[2] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }],
                    Body: Expr.Tuple { Items: [Expr.Literal tag, var payload, Expr.RecordAccess value] }
                }
                || !source.Projects(value) || !AttributeLiteral.TryNormalizeConstant(payload, out var empty))
            {
                return null;
            }

            return invalid =>
            {
                owner.EmitAtomTest(0, key.Name, invalid);
                EmitOwnedRecordHeap(4, 0);
                EmitSavedRecordField(2, value.Index, 0);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(tag.Value);
                owner.LiteralOperand(empty);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(3);
            };
        }

        private void EmitMeasuredFailure(MeasuredFailure failure, BeamSourceLocation previous, bool projected)
        {
            int frame = 3;
            var at = previous;
            for (int i = 0; i < failure.Effects.Length; i++)
            {
                var effect = failure.Effects[i];
                EmitSavedRecordField(frame - 1, effect.Position, 0);
                // Slot zero owns either the selected field or its containing
                // tuple. Move it over the record only after the last projection.
                int keep = i + 1 == failure.Effects.Length ? 1 : 2;
                if (frame > keep)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        frame - keep
                    );
                    EmitRangeTrim(frame - keep, keep);
                    frame = keep;
                }
                at = EmitBranchCall(effect.Call, at);
            }

            if (projected)
            {
                ReloadOutgoingY(0, 0);
            }
            else
            {
                EmitSavedRecordField(0, 1, 0);
            }

            EmitRangeTrim(1, 0);
            EmitBranchCall(failure.Format, at);
            EmitOwnedRecordHeap(3, 1);
            EmitWrappingPair(failure.Tag, 0);
            owner.EmitFrameReturn(0);
        }

        private void EmitMeasuredSize(int tag, int register) =>
            owner.EmitTypedRegister(
                register,
                IntegerTypeBits,
                0,
                MaximumBitSize,
                tag
            );

        private void EmitMeasuredResult(MeasuredRecordSource source, MeasuredResult row, BeamSourceLocation previous)
        {
            bool keep = row.Effect is null;
            int frame = keep ? 3 : 2;
            int size = keep ? 1 : 0;
            int prior = !keep && source.FromCall ? 1 : 0;
            var at = previous;
            if (row.Effect is { } action)
            {
                EmitSavedRecordField(2, action.Position, 0);
                if (source.FromCall)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        1
                    );
                }
                EmitRangeTrim(1, 2);
                at = EmitBranchCall(action.Call, at);
                if (row.BodySize is { } recompute)
                {
                    EmitStateByteSize(
                        recompute,
                        0,
                        0,
                        0,
                        YRegisterTag
                    );
                    at = CallLocation(recompute, at);
                }
            }

            EmitSavedRecordField(frame - 1, row.Prior, prior);
            EmitAccumulatorOperation(
                row.Add,
                source.FromCall ? 2 : 1,
                () =>
            {
                owner.Operand(XRegisterTag, prior);
                EmitMeasuredSize(source.FromCall ? XRegisterTag : YRegisterTag, size);
            },
                0,
                ref at
            );

            int width = source.FromCall ? 3 : 2;
            EmitOwnedRecordHeap(width + 1 + (keep ? source.Limit.Arity + 1 : 0), 1);
            if (keep)
            {
                EmitOwnedRecordUpdate(
                    source.Limit.Arity,
                    YRegisterTag,
                    2,
                    0,
                    [(row.Updated, XRegisterTag, 0, null)],
                    operandType: NumberTypeBits
                );
            }

            owner.EmitTupleHeader(XRegisterTag, width);
            owner.LiteralOperand(row.Result);
            if (source.FromCall)
            {
                owner.Operand(YRegisterTag, 0);
            }
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(frame);
        }

        private void EmitMeasuredRows(
            MeasuredRecordSource source,
            MeasuredResult full,
            MeasuredResult partial,
            BeamSourceLocation previous,
            int invalid
        )
        {
            int less = Label();
            var at = previous;
            if (full.GuardSize is { } check)
            {
                owner.Op(IsBinary, LabelTag, invalid);
                owner.Operand(YRegisterTag, 0);
                EmitStateByteSize(
                    check,
                    0,
                    1,
                    1,
                    YRegisterTag
                );
                at = CallLocation(check, at);
            }
            else
            {
                owner.EmitAtomTest(0, full.Key.Name, invalid);
                EmitSavedRecordField(2, source.Limit.Index, 0);
            }

            Compare(ExactEqualTest, less);
            EmitMeasuredResult(source, full, at);
            Mark(less);
            Compare(IsLess, invalid);
            EmitMeasuredResult(source, partial, at);

            void Compare(byte op, int fail)
            {
                owner.Op(op, LabelTag, fail);
                EmitMeasuredSize(source.FromCall ? XRegisterTag : YRegisterTag, 1);
                owner.Operand(source.FromCall ? YRegisterTag : XRegisterTag, source.FromCall ? 1 : 0);
            }
        }

        private bool TryEmitMeasuredRecordRows(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [var first, _]
                || ReadConvertedState(function) is not { } fallback || ReadMeasuredRecordSource(first) is not { } source
                || ReadMeasuredRow(source, source.Choice.Clauses[0], true) is not { } full
                || ReadMeasuredRow(source, source.Choice.Clauses[1], false) is not { } partial
                || !full.Key.Equals(partial.Key) || ReadMeasuredFailure(source) is not { } failed
                || source.FromCall && full.Key.Equals(failed.Key))
            {
                return false;
            }
            var terminal = source.FromCall ? ReadMeasuredTerminal(source) : null;
            if (source.FromCall && terminal is null)
            {
                return false;
            }

            int retry = Label();
            int invalid = Label();
            int atom = Label();
            int state = function.Arity - 1;
            owner.EmitRecordTest(
                retry,
                XRegisterTag,
                state,
                Term.A(source.Limit.Name),
                source.Limit.Arity
            );
            owner.EmitTuplePart(state, source.Key, function.Arity);
            owner.EmitAtomTest(function.Arity, source.Kind.Name, retry);
            if (source.Measure is { } measure)
            {
                owner.Op(IsBinary, LabelTag, retry);
                owner.Operand(XRegisterTag, 0);
                EmitFrameAllocation(2, 3);
                EmitFrameInitialization(0, 2);
                SaveOutgoingX(1, 2);
                EmitStateByteSize(
                    measure,
                    0,
                    2,
                    1,
                    destinationTag: YRegisterTag
                );
                owner.EmitTuplePart(1, source.Argument, 1);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                var at = EmitBranchCall(source.Operation, CallLocation(measure, location));
                SaveOutgoingX(0, 0);
                owner.Op(IsTuple, LabelTag, atom);
                owner.Operand(XRegisterTag, 0);
                EmitProvenTupleTag(
                    0,
                    failed.Key,
                    2,
                    invalid
                );
                EmitMeasuredFailure(failed, at, false);

                Mark(atom);
                EmitMeasuredRows(
                    source,
                    full,
                    partial,
                    at,
                    invalid
                );
            }
            else
            {
                int success = Label();
                int error = Label();
                EmitFrameAllocation(1, 3);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(0, 2);
                EmitRangeProjection(0, source.Limit.Index, 1);
                owner.EmitTuplePart(0, source.Argument, 0);
                ReloadOutgoingY(1, 1);
                var at = EmitBranchCall(source.Operation, location);
                owner.Op(IsTuple, LabelTag, atom);
                owner.Operand(XRegisterTag, 0);
                owner.Op(TestArity, LabelTag, invalid);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.EmitTuplePart(0, 0, 1);
                EmitRangeProjection(0, 1, 0);
                EmitAtomMatrixSelection(1, invalid, new[] { (full.Key, success), (failed.Key, error) }.OrderBy(p => p.Item1, AtomDispatchOrder));
                Mark(success);
                EmitMeasuredRows(
                    source,
                    full,
                    partial,
                    at,
                    invalid
                );
                Mark(error);
                EmitMeasuredFailure(failed, at, true);
                Mark(atom);
                terminal!(invalid);
            }

            Mark(retry);
            EmitConvertedState(fallback);
            Mark(invalid);
            if (CaseSourceLocation(source.Choice) is { } line)
            {
                owner.EmitLine(line);
            }
            owner.Op(CaseEnd, source.FromCall ? XRegisterTag : YRegisterTag, 0);

            return true;
        }
    }
}
