using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private void EmitTotalBinaryBif(
            string operation,
            Action first,
            Action second,
            int destination = 0
        )
        {
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, operation, 2));
            first();
            second();
            owner.Operand(XRegisterTag, destination);
        }

        private bool TryEmitProjectedClockBounds(FunctionDefinition function, int failure)
        {
            if (function.Arity != 2 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple source, Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable cutoff]
                    }],
                    Body: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable tested, Right: Expr.Variable bound }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple other, Erlang.Pattern.Variable limit],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable now, Value: Expr.Call
                            {
                                Module: ErlangModuleNames.Module,
                                DynamicRemote: false, Function: MonotonicClockFunction, Arguments: []
                            } read
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable elapsed, Value: Expr.Call
                            {
                                Module: ErlangModuleNames.Module,
                                DynamicRemote: false, Function: ConvertClockUnitFunction, Arguments: [
                                    Expr.Binary
                                {
                                    Operator: ErlangOperators.Minus, Left: Expr.Variable current,
                                    Right: Expr.Variable start
                                } subtract, var from, var to]
                            } convert
                        },
                            Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable duration, Right: Expr.Variable maximum }]
                    }
                }]
                || ReadSingleTupleField(source) is not { Field: Erlang.Pattern.Variable stamp } first
                || ReadSingleTupleField(other) is not { Field: Erlang.Pattern.Variable time } second
                || !first.Tag.Equals(second.Tag) || source.Items.Count != other.Items.Count || first.Index != second.Index
                || !DistinctBindings(stamp, cutoff) || stamp.Name != tested.Name || cutoff.Name != bound.Name
                || !DistinctBindings(
                    time,
                    limit,
                    now,
                    elapsed
                ) || current.Name != now.Name || time.Name != start.Name
                || duration.Name != elapsed.Name || limit.Name != maximum.Name
                || !TryFoldSourceConstant(from, out var sourceUnit) || !TryFoldSourceConstant(to, out var targetUnit))
            {
                return false;
            }

            int relative = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                first.Tag,
                source.Items.Count
            );
            owner.EmitTuplePart(0, first.Index, 0);
            owner.EmitRecordTest(
                relative,
                XRegisterTag,
                1,
                tag,
                2
            );
            owner.EmitTuplePart(1, 1, 1);
            EmitTotalBinaryBif(ErlangOperators.Less, () => owner.Operand(XRegisterTag, 1), () => owner.Operand(XRegisterTag, 0));
            owner.instructions.WriteByte(Return);
            Mark(relative);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(1, 1);
            var at = EmitBranchCall(read, location);
            owner.EmitArithmeticLine(subtract.SourceLine, ref at);
            EmitCheckedArithmetic(subtract.Operator, 1);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(targetUnit, 2);
            owner.EmitConstant(sourceUnit, 1);
            EmitRangeTrim(1, 1);
            EmitBranchCall(convert, at);
            EmitTotalBinaryBif(ErlangOperators.Less, () => owner.EmitTypedRegister(0, IntegerTypeBits), () => owner.Operand(YRegisterTag, 0));
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool HasSelectedRecordArgument(
            FunctionDefinition function,
            int input,
            string name,
            int width
        )
        {
            if (HasProvenRecordInput(
                function,
                input,
                name,
                width
            ))
            {
                return true;
            }

            return HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, site) =>
                site.Arguments[input] is Expr.Variable value
                && caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, site)) is { Body: Expr.Case decision }
                && decision.Clauses.Any(row => row.Patterns is [AliasPattern alias]
                    && TryReadPatternAlias(alias, out var binding, out var pattern) && value.Name == binding.Name
                    && pattern is Erlang.Pattern.Tuple tuple && tuple.Items.Count == width
                    && tuple.Items[0] is Erlang.Pattern.Literal { Value: Atom tag } && tag.Name == name
                    && HasUnshadowedInvocation(row, site))
            );
        }

        private bool TryEmitMapSelectedFieldTest(FunctionDefinition function)
        {
            if (function.Arity != 2 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [MapPattern { Fields.Count: > 0 } map, Erlang.Pattern.Variable record],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual or ErlangOperators.ExactNotEqual,
                        Left: Expr.RecordAccess { Value: Expr.Variable source } field, Right: var constant
                    } comparison
                },
                { Guard: null, Patterns: var catchAll, Body: var normal }]
                || IsWildcard(record) || source.Name != record.Name || !IndependentVariables(catchAll)
                || map.Fields.Count >= FirstReservedXRegister - 2 || !TryFoldSourceConstant(normal, out var fallback)
                || !TryFoldSourceConstant(constant, out var expected))
            {
                return false;
            }

            var fields = new SortedDictionary<Atom, Term>(AtomDispatchOrder);
            foreach (var item in map.Fields)
            {
                if (item.Key is not Expr.Literal { Value: Atom key } || ReadClosedTuplePatternLiteral(item.Value) is not { } value
                    || !fields.TryAdd(key, value))
                {
                    return false;
                }
            }

            if (!HasSelectedRecordArgument(
                function,
                1,
                field.Name,
                field.Arity
            ))
            {
                return false;
            }

            bool proven = owner.HasMapEntryFact((function.Name, 2), 0) || HasAliasedEntryPattern(function, 0, p => p is MapPattern);
            int miss = Label();
            if (!proven)
            {
                owner.Op(IsMap, LabelTag, miss);
                owner.Operand(XRegisterTag, 0);
            }

            var reads = fields.Keys.Select((key, i) => (key, (int)XRegisterTag, i + 1 == fields.Count ? 0 : i + 2)).ToArray();
            EmitKnownMapFields(
                XRegisterTag,
                0,
                miss,
                reads
            );
            foreach (var (key, _, register) in reads)
            {
                EmitColumnComparison(register, fields[key], miss);
            }

            owner.EmitTuplePart(1, field.Index, 0);
            EmitTotalBinaryBif(comparison.Operator, () => owner.Operand(XRegisterTag, 0), () => owner.LiteralOperand(expected));
            owner.instructions.WriteByte(Return);
            Mark(miss);
            owner.EmitLiteralReturn(fallback);

            return true;
        }
    }
}
