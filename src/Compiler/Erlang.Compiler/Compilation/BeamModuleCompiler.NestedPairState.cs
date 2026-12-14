using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record NestedState(
            Atom Tag,
            int Width,
            Erlang.Pattern.Variable? Alias,
            int Index,
            Atom Key,
            Erlang.Pattern.Variable Value
        )
        {
            public bool Owns(Expr.RecordAccess read) => read.Name == Tag.Name && read.Arity == Width
                && read.Value is Expr.Variable variable && variable.Name == Alias?.Name;
        }

        private static NestedState? ReadNestedState(Erlang.Pattern pattern)
        {
            Erlang.Pattern.Variable? binding = null;
            if (pattern is AliasPattern alias)
            {
                if (!TryReadPatternAlias(alias, out var variable, out pattern) || IsWildcard(variable))
                {
                    return null;
                }
                binding = variable;
            }
            if (pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom name }, ..] } shape)
            {
                return null;
            }
            NestedState? match = null;
            for (int i = 1; i < shape.Items.Count; i++)
            {
                var item = shape.Items[i];
                if (IsWildcard(item))
                {
                    continue;
                }
                if (match is not null || item is not Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom key },
                        Erlang.Pattern.Variable value]
                    } || IsWildcard(value) || binding?.Name == value.Name)
                {
                    return null;
                }
                match = new(
                    name,
                    shape.Items.Count,
                    binding,
                    i,
                    key,
                    value
                );
            }

            return match;
        }

        private sealed record ProjectedFields(
            Expr.Match Match,
            Expr.RecordAccess Read,
            Erlang.Pattern.Variable First,
            Erlang.Pattern.Variable Last
        );

        private static ProjectedFields? ReadProjectedFields(
            Expr expression,
            string alias,
            string? tag = null,
            int? width = null
        )
        {
            if (expression is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Variable first, Erlang.Pattern.Variable last]
                    },
                    Value: Expr.RecordAccess { Value: Expr.Variable subject } read
                } match
                || subject.Name != alias || tag is not null && tag != read.Name || width is int count && count != read.Arity
                || !IndependentVariables([first, last], new Erlang.Pattern.Variable(alias)))
            {
                return null;
            }

            return new(
                match,
                read,
                first,
                last
            );
        }

        private void EmitProjectedFailure(int label, ProjectedFields projection, int register)
        {
            Mark(label);
            owner.EmitLine(new(projection.Match.PreprocessorFile ?? location.File, projection.Match.SourceLine));
            owner.Op(BadMatch, XRegisterTag, register);
        }

        private void EmitPairResult(Atom key, int frame)
        {
            EmitOwnedRecordHeap(3, 1);
            EmitWrappingPair(key, 0);
            owner.EmitFrameReturn(frame);
        }

        private bool ReturnsLiteralPair(Expr.Call call) => call.Module is null && !call.DynamicRemote
            && localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var target)
            && !owner.IsDeclaredNative((target.Name, target.Arity)) && target.Clauses.Count != 0
            && target.Clauses.All(clause => (clause.Body is Expr.Sequence body ? body.Items[^1] : clause.Body)
                is Expr.Tuple { Items: [Expr.Literal, _] });

        private bool TryEmitThreadedPairState(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable state, ..] parameters,
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Call init },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable second, Value: Expr.Call
                            {
                                Arguments: [
                                Expr.Variable data, Expr.RecordUpdate
                                {
                                    Value: Expr.Variable a,
                                    Fields: [{ Index: var slot, Value: Expr.Variable one }]
                                } left]
                            } next
                        },
                            Expr.Call
                        {
                            Arguments: [Expr.RecordUpdate
                            {
                                Value: Expr.Variable b,
                                Fields: [{ Index: var position, Value: Expr.Variable two }]
                            } right, ..]
                        } finish]
                    }
                }]
                || parameters.Count < 3 || parameters.Any(p => p is not Erlang.Pattern.Variable)
                || !DistinctBindings([.. parameters.Cast<Erlang.Pattern.Variable>(), first, second]) || input.Name != data.Name
                || !MatchesVariables(init.Arguments, state) || state.Name != a.Name || state.Name != b.Name || slot != position
                || first.Name != one.Name || second.Name != two.Name || left.Name != right.Name || left.Arity != right.Arity
                || left.Arity >= RecordUpdateArityLimit || !ReturnsLiteralPair(init) || !ReturnsLiteralPair(next)
                || !MatchesVariables(finish.Arguments.Skip(1).ToArray(), parameters.Skip(2).Cast<Erlang.Pattern.Variable>().ToArray())
                || !TryResolveOrdinaryCallTarget(finish, out _) || !HasProvenRecordInput(
                    function,
                    1,
                    left.Name,
                    left.Arity
                ))
            {
                return false;
            }
            int count = parameters.Count;
            EmitBranchFrame(count, 0);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(init, location);
            EmitOwnedRecordHeap(left.Arity + 1, 1);
            EmitOwnedRecordUpdate(
                left.Arity,
                YRegisterTag,
                count - 2,
                1,
                [(slot, XRegisterTag, 0, null)],
                operandType: TupleTypeBits
            );
            ReloadOutgoingY(count - 1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                count - 1
            );
            EmitRangeTrim(1, count - 1);
            at = EmitBranchCall(next, at);
            EmitOwnedRecordHeap(right.Arity + 1, 1);
            EmitStackRecordUpdate(
                right.Arity,
                count - 3,
                true,
                (slot, XRegisterTag, 0, TupleTypeBits)
            );
            ReloadOutgoingY(count - 2, count - 2);
            for (int i = count - 3; i > 0; --i)
            {
                ReloadOutgoingY(count - 3 - i, i);
            }
            EmitRetiredBranch(finish, count - 1, at);

            return true;
        }

        private bool TryEmitOptionalMeasuredPair(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [var pattern], Body: Expr.Sequence
                    {
                        Items: [var left, var right,
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable initial, Value: Expr.Call
                            {
                                Arguments: [var option, Expr.Variable first, Expr.Variable second]
                            } init
                        },
                        Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom tag }, Expr.If
                            {
                                Clauses: [
                                {
                                    Guard: var guard, Body: Expr.Sequence
                                    {
                                        Items: [
                                Expr.Match
                                        {
                                            Pattern: Erlang.Pattern.Variable amount,
                                            Value: Expr.Call { Function: AutoImportNames.ByteSize } size
                                        },
                                Expr.Call
                                        {
                                            Arguments: [Expr.Variable accumulator,
                                    Expr.List { Tail: null, Items: [var prefix, Expr.Variable payload] }]
                                        } append]
                                    }
                                },
                                { Guard: var otherwise, Body: Expr.Variable same }]
                            }]
                        }]
                    }
                }]
                || ReadNestedState(pattern) is not { Alias: { } state } nested
                || ReadProjectedFields(
                    left,
                    state.Name,
                    nested.Tag.Name,
                    nested.Width
                ) is not { } a
                || ReadProjectedFields(
                    right,
                    state.Name,
                    nested.Tag.Name,
                    nested.Width
                ) is not { } b
                || !IndependentVariables(
                    [a.First, a.Last, b.First, b.Last],
                    state,
                    nested.Value,
                    initial,
                    amount
                )
                || !DistinctBindings(
                    initial,
                    amount,
                    a.Last,
                    b.First
                ) || !TryFoldSourceConstant(option, out var value)
                || first.Name != b.First.Name || second.Name != a.Last.Name || accumulator.Name != initial.Name || same.Name != initial.Name
                || !IsUnaryEntryTest(guard, AutoImportNames.IsBinary, nested.Value) || !IsDefaultGuard(otherwise)
                || !MatchesVariables(size.Arguments, nested.Value) || !owner.ResolvesErlangBif(size) || payload.Name != nested.Value.Name
                || ReadDynamicFields(prefix) is not { Parts: [{ Kind: BitSegmentTypes.Integer, Value: Expr.Variable count }] } bits
                || count.Name != amount.Name || !TryResolveOrdinaryCallTarget(init, out _) || !TryResolveOrdinaryCallTarget(append, out _)
                || !HasProvenRecordInput(
                    function,
                    0,
                    nested.Tag.Name,
                    nested.Width
                ))
            {
                return false;
            }

            int done = Label();
            int secondBad = Label();
            int firstBad = Label();
            owner.EmitTuplePart(0, nested.Index, 1);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                nested.Key,
                2
            );
            owner.EmitTuplePart(0, a.Read.Index, 2);
            owner.EmitTupleCheck(2, 2, firstBad);
            owner.EmitTuplePart(0, b.Read.Index, 0);
            owner.EmitTupleCheck(0, 2, secondBad);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(1, 0);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(2, 1, 2);
            owner.EmitConstant(value, 0);
            EmitBranchCall(init, location);
            owner.EmitTuplePart(
                0,
                1,
                1,
                YRegisterTag
            );
            owner.Op(IsBinary, LabelTag, done);
            owner.Operand(XRegisterTag, 1);
            EmitStateByteSize(
                size,
                1,
                2,
                2
            );
            var at = EmitDynamicFields(
                bits,
                3,
                2,
                2 * ConsHeapWords,
                CallLocation(size, location),
                _ => owner.EmitTypedRegister(
                    2,
                    IntegerTypeBits,
                    0,
                    MaximumBitSize
                )
            );
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 1, 1);
            EmitRangeTrim(1, 0);
            EmitBranchCall(append, at);
            EmitPairResult(tag, 0);
            Mark(done);
            EmitPairResult(tag, 1);
            EmitProjectedFailure(secondBad, b, 0);
            EmitProjectedFailure(firstBad, a, 2);

            return true;
        }
    }
}
