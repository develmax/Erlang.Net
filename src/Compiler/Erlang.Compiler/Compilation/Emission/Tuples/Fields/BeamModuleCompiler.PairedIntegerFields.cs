using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPairedIntegerFields(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable a, Value: Expr.Call { Function: ErlangClockNames.UniqueInteger, Arguments: [] } first },
                        Expr.Match { Pattern: Erlang.Pattern.Variable b, Value: Expr.Call { Function: ErlangClockNames.UniqueInteger, Arguments: [] } second },
                        Expr.Match { Pattern: Erlang.Pattern.Variable left, Value: Expr.Call read },
                        Expr.Match { Pattern: Erlang.Pattern.Variable right, Value: Expr.Call next },
                        var bits
                    ]
                    }
                }] || !DistinctBindings(
                    input,
                    a,
                    b,
                    left,
                    right
                ) || !owner.ResolvesErlangBif(first) || !owner.ResolvesErlangBif(second)
                || ReadDynamicFields(bits) is not { Parts: [{ Value: Expr.Variable x }, { Value: Expr.Variable y }] } result
                || x.Name != left.Name || y.Name != right.Name)
            {
                return false;
            }

            var stages = new List<(Expr.Call Call, Term First, Term Last, DynamicFields Field)>();
            foreach (var (stage, source) in new[] { (read, a), (next, b) })
            {
                if (stage.Arguments is not [var leading, Expr.Variable parameter, var field, var final]
                    || !TryResolveOrdinaryCallTarget(stage, out var module) || parameter.Name != input.Name
                    || !TryFoldSourceConstant(leading, out var prefix) || !TryFoldSourceConstant(final, out var suffix)
                    || ReadDynamicFields(field) is not
                    {
                        Parts: [{ Kind: BitSegmentTypes.Integer, Value: Expr.Variable value }]
                    } part || value.Name != source.Name)
                {
                    return false;
                }

                stages.Add((stage with { Module = module }, prefix, suffix, part));
            }

            // The second integer is still live in X0 while building the first
            // segment. Reuse the consumed integer slot, then the input slot.
            EmitBranchFrame(1, 1);
            var previous = EmitBranchCall(first with { Module = ErlangModuleNames.Module }, location);
            SaveOutgoingX(0, 0);
            previous = EmitBranchCall(second with { Module = ErlangModuleNames.Module }, previous);
            for (int index = 0; index < stages.Count; index++)
            {
                var stage = stages[index];
                previous = EmitDynamicFields(
                    stage.Field,
                    1,
                    2,
                    0,
                    previous,
                    _ => owner.EmitTypedRegister(0, IntegerTypeBits, registerTag: YRegisterTag)
                );
                if (index == 0)
                {
                    SaveOutgoingX(0, 0);
                }

                ReloadOutgoingY(1, 1);
                if (index != 0)
                {
                    SaveOutgoingX(0, 1);
                }

                owner.EmitConstant(stage.Last, 3);
                if (index != 0)
                {
                    EmitRangeTrim(1, 1);
                }

                owner.EmitConstant(stage.First, 0);
                previous = EmitBranchCall(stage.Call, previous);
            }

            EmitDynamicFields(
                result,
                1,
                0,
                0,
                previous,
                index => owner.Operand(index == 0 ? YRegisterTag : XRegisterTag, 0)
            );
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitComparedRecordExits(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [var message, var state],
                    Body: Expr.Tuple { Items: [var primary, var secondary, Expr.Variable selected] }
                },
                {
                    Guard: null, Patterns: [_, Erlang.Pattern.Variable retained],
                    Body: Expr.Tuple { Items: [var alternate, Expr.Variable other] }
                } fallback
                ] || !HasUnconditionalParameters(fallback) || IsWildcard(retained) || other.Name != retained.Name
                || ReadEventRecord(message) is not { Alias: null, Fields.Count: 1 } left
                || ReadEventRecord(state) is not { Alias: { } binding, Fields.Count: 1 } right || selected.Name != binding.Name
                || !right.Fields.TryGetValue(left.Fields.Single().Key, out int rightField)
                || !TryFoldSourceConstant(primary, out var tag) || !TryFoldSourceConstant(secondary, out var detail)
                || !TryFoldSourceConstant(alternate, out var defaultTag))
            {
                return false;
            }

            int skip = Label();
            EmitDetailRecordTest(
                0,
                left.Count,
                left.Tag,
                skip
            );
            EmitDetailRecordTest(
                1,
                right.Count,
                right.Tag,
                skip
            );
            owner.EmitTuplePart(1, rightField, 2);
            owner.EmitTuplePart(0, left.Fields.Single().Value, 0);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(4, 2);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(tag);
            owner.LiteralOperand(detail);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(skip);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(defaultTag);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitWrappedCallIdentity(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not
                [
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [.., Expr.Tuple { Items: [var tag, Expr.Variable last] }] } call,
                        Clauses: [
                        { Guard: null, Patterns: [var shape], Body: var constant },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable retained], Body: Expr.Variable other }
                        ]
                    }
                } clause] || !HasUnconditionalParameters(clause) || function.Arity < 1 || call.Arguments.Count != function.Arity
                || !TryResolveOrdinaryCallTarget(call, out var module) || !TryFoldSourceConstant(tag, out var wrapper)
                || !TryFoldSourceConstant(constant, out var result) || ReadEventRecord(shape) is not { Alias: null, Fields.Count: 0 } reply
                || IsWildcard(retained) || other.Name != retained.Name)
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. parameters, retained]) || parameters[^1].Name != last.Name
                || !MatchesVariables(call.Arguments.SkipLast(1).ToArray(), parameters[..^1]))
            {
                return false;
            }

            int fallback = Label();
            EmitFrameAllocation(function.Arity, 0, 3);
            owner.EmitTupleHeader(XRegisterTag, 2, function.Arity - 1);
            owner.LiteralOperand(wrapper);
            owner.Operand(XRegisterTag, function.Arity - 1);
            EmitBranchCall(call with { Module = module }, location);
            EmitDetailRecordTest(
                0,
                reply.Count,
                reply.Tag,
                fallback
            );
            owner.EmitConstant(result, 0);
            owner.EmitFrameReturn(0);
            Mark(fallback);
            owner.EmitFrameReturn(0);

            return true;
        }
    }
}
