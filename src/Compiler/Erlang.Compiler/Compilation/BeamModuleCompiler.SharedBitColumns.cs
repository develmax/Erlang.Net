using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record BinaryPreviewColumn(
            Expr.Call Empty,
            Term Default,
            BitSegment Segment,
            int Size,
            int Skip,
            int TailUnit,
            ColumnListCall Prefix,
            ColumnListCall Whole
        );

        private BinaryPreviewColumn? ReadBinaryPreviewColumn(Expr expression, Erlang.Pattern.Variable input, params Erlang.Pattern.Variable[] scope)
        {
            if (expression is not Expr.Case
                {
                    Value: Expr.Variable source, Clauses: [
                    { Guard: null, Patterns: [BitPattern { Segments.Count: 0 }], Body: Expr.Call { Arguments: [var empty] } blank },
                    {
                        Guard: null, Patterns: [BitPattern
                        {
                            Segments: [
                            { Value: Erlang.Pattern.Variable capture, Specification: { Type: BitSegmentTypes.Binary } segment },
                            { Value: var unused, Specification: { Type: BitSegmentTypes.Binary } gap },
                            { Value: var rest, Specification: { Type: BitSegmentTypes.Binary, Size: null } tail }]
                        }], Body: var shortened
                    },
                    { Guard: null, Patterns: [var otherwise], Body: var all }]
                }
                || input.Name != source.Name || !DistinctBindings([.. scope, capture, input])
                || !IsWildcard(unused) || !IsWildcard(rest) || !IsWildcard(otherwise)
                || !TryFoldSourceConstant(empty, out var value) || !TryResolveOrdinaryCallTarget(blank, out _)
                || FixedSize(segment) is not int size || size <= 0 || FixedSize(gap) is not int count || count <= 0
                || segment.Unit <= 0 || gap.Unit <= 0 || tail.Unit <= 0 || size * segment.Unit > int.MaxValue - count * gap.Unit
                || ReadColumnList(shortened, 1, 1) is not { } prefix || !MatchesVariables(prefix.Values, capture)
                || ReadColumnList(all, 1, 1) is not { } whole || !MatchesVariables(whole.Values, input))
            {
                return null;
            }

            return new(
                blank,
                value,
                segment,
                size,
                count * gap.Unit,
                tail.Unit,
                prefix,
                whole
            );
        }

        private void EmitBinaryPreviewColumn(
            BinaryPreviewColumn plan,
            int slot,
            int frame,
            BeamSourceLocation at
        )
        {
            int prefix = Label();
            int other = Label();
            owner.Op(StartBinaryMatch, LabelTag, other);
            owner.Operand(YRegisterTag, slot);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBinaryEnd(prefix);
            owner.EmitConstant(plan.Default, 0);
            EmitRetiredBranch(plan.Empty, frame, at);
            Mark(prefix);
            const int ensureOperands = 3;
            const int fieldOperands = 6;
            const int skipOperands = 2;
            EmitBitMatchHeader(
                0,
                other,
                ensureOperands + fieldOperands + skipOperands,
                plan.Size * plan.Segment.Unit + plan.Skip,
                plan.TailUnit
            );
            EmitBitSegment(
                plan.Segment,
                plan.Size,
                1,
                XRegisterTag,
                1
            );
            owner.Operand(AtomTag, owner.Intern(SkipBits));
            owner.Operand(BeamWire.UnsignedTag, plan.Skip);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            owner.EmitConstant(plan.Prefix.Prefix[0], 0);
            EmitRetiredBranch(plan.Prefix.Call, frame, at);
            Mark(other);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, slot), null, 1);
            owner.EmitConstant(plan.Whole.Prefix[0], 0);
            EmitRetiredBranch(plan.Whole.Call, frame, at);
        }

        private bool TryEmitSharedBinaryOutput(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable payload]
                    },
                        Erlang.Pattern.Variable data, var source],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                            {
                                Arguments: [Expr.Literal key, Expr.Variable input]
                            } lookup
                        }, var effect, var decision]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom alternate },
                        Erlang.Pattern.Variable reason]
                    }, var ignored, var unused], Body: var other
                }]
                || tag.Equals(alternate) || !DistinctBindings(payload, data, result) || data.Name != input.Name
                || IsWildcard(reason) || !IndependentVariables([ignored, unused], reason)
                || ReadEventRecord(source) is not { Alias: null } record || new[] { payload, data, result }.Any(v => record.Fields.ContainsKey(v.Name))
                || ReadColumnList(effect, 1, 1) is not { Values: [Expr.Call { Arguments: [Expr.Variable detail, Expr.Variable value] } describe] } column
                || detail.Name != payload.Name || !record.Fields.TryGetValue(value.Name, out int index)
                || ReadColumnList(other, 1, 1) is not { Values: [Expr.Call format] } direct || !MatchesVariables(format.Arguments, reason)
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !TryResolveOrdinaryCallTarget(describe, out _)
                || !TryResolveOrdinaryCallTarget(format, out _) || !HasDominatingRecordInput(
                    function,
                    2,
                    record.Tag.Name,
                    record.Count
                )
                || ReadBinaryPreviewColumn(decision, result, [payload, data, .. record.Fields.Keys.Select(name => new Erlang.Pattern.Variable(name))])
                    is not { } plan)
            {
                return false;
            }
            owner.EmitTupleCheck(0, 2, failure);
            owner.EmitTuplePart(0, 0, 3);
            owner.EmitTuplePart(0, 1, 4);
            EmitColumnCases(new Dictionary<Atom, Action> { [tag] = Extended, [alternate] = Simple }, 3, failure);

            return true;

            void Extended()
            {
                EmitFrameAllocation(5, 2);
                SaveOutgoingX(4, 0);
                SaveOutgoingX(2, 1);
                owner.EmitConstant(key.Value, 0);
                var at = EmitBranchCall(lookup, location);
                owner.EmitTuplePart(
                    1,
                    index,
                    1,
                    YRegisterTag
                );
                SaveOutgoingX(0, 1);
                ReloadOutgoingY(0, 0);
                owner.EmitSlotKills([0]);
                at = EmitBranchCall(describe, at);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitSingleColumn(column);
                at = EmitBranchCall(column.Call, at);
                EmitBinaryPreviewColumn(
                    plan,
                    1,
                    2,
                    at
                );
            }

            void Simple()
            {
                EmitFrameAllocation(5, 0);
                owner.MoveToX0(XRegisterTag, 4);
                var at = EmitBranchCall(format, location);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitSingleColumn(direct);
                EmitRetiredBranch(direct.Call, 0, at);
            }
        }
    }
}
