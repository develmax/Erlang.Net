using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProjectedBitResult(
            Expr.Call? Measure,
            EntryCall[] Convert,
            Expr.Bits Binary,
            List<BinaryConstructionSegment> Segments,
            string Converted,
            bool Saved
        );

        private ProjectedBitResult? ReadProjectedBitResult(Expr body, Erlang.Pattern.Variable input, bool binaryInput)
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: var conversion }, Expr.Bits bits]
                }
                || !DistinctBindings(input, name))
            {
                return null;
            }

            var calls = new List<EntryCall>();
            while (conversion is Expr.Call { Arguments: [var argument] } call && TryResolveOrdinaryCallTarget(call, out var module))
            {
                calls.Add(new EntryCall(
                    call,
                    module,
                    [],
                    []
                ));
                conversion = argument;
            }

            if (calls.Count == 0 || calls[0] is not
                {
                    Module: ErlangModuleNames.Module, Call.Function: AutoImportNames.ListToBinary or AutoImportNames.IolistToBinary
                })
            {
                return null;
            }

            Expr.Call? measure = null;
            if (conversion is Expr.Call size && binaryInput && IsDirectStateBif(size, AutoImportNames.ByteSize, input.Name))
            {
                measure = size;
            }
            else if (conversion is not Expr.Variable original || original.Name != input.Name)
            {
                return null;
            }

            bool saved = false;
            bool used = false;
            foreach (var segment in bits.Segments)
            {
                if (segment.Value is Expr.Variable field && segment is
                    { Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit, Size: null, IsStringLiteral: false })
                {
                    if (field.Name == name.Name)
                    {
                        used = true;
                    }
                    else if (field.Name == input.Name && binaryInput)
                    {
                        saved = true;
                    }
                    else
                    {
                        return null;
                    }
                }
                else if (!TryFoldSourceConstant(new Expr.Bits([segment]), out var literal)
                    || literal is not BitString { IsBinary: true })
                {
                    return null;
                }
            }

            if (!used)
            {
                return null;
            }

            calls.Reverse();
            var segments = ReadBinaryConstruction(bits);
            if (segments.Any(segment => segment.Bytes is null && (segment.Value is not Expr.Variable
                || segment.Kind is not (BinaryAppendSegment or BitSegmentTypes.Binary))))
            {
                return null;
            }

            return new(
                measure,
                calls.ToArray(),
                bits,
                segments,
                name.Name,
                saved
            );
        }

        private void EmitProjectedBitResult(ProjectedBitResult plan)
        {
            int frame = plan.Saved ? 1 : 0;
            EmitFrameAllocation(1, frame);
            if (plan.Saved)
            {
                SaveOutgoingX(0, 0);
            }

            var at = location;
            if (plan.Measure is { } size)
            {
                owner.EmitCallLine(size, location);
                owner.Op(GcBifOne, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, size.Function, 1));
                owner.EmitTypedRegister(0, MatchableTypeBits, unit: BitSyntaxDefaults.BinaryUnit);
                owner.Operand(XRegisterTag, 0);
                at = CallLocation(size, location);
            }

            at = EmitProjectionChain(plan.Convert, at);
            EmitBinaryConstructionHeader(
                plan.Binary,
                plan.Segments,
                1,
                null,
                at
            );
            foreach (var segment in plan.Segments)
            {
                if (!EmitBinaryConstructionSegment(segment))
                {
                    int source = ((Expr.Variable)segment.Value).Name == plan.Converted ? XRegisterTag : YRegisterTag;
                    owner.EmitTypedRegister(
                        0,
                        MatchableTypeBits,
                        registerTag: source,
                        unit: BitSyntaxDefaults.BinaryUnit
                    );
                    owner.LiteralOperand(((Expr.Literal)segment.Size).Value);
                }
            }

            owner.EmitFrameReturn(frame);
        }

        private bool TryEmitProjectedBinaryResults(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 1)
            {
                return false;
            }

            if (function.Clauses is [
                { Guard: null, Patterns: [var empty], Body: Expr.Call { Arguments.Count: 0 } tail },
                { Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: var body }]
                && IsEmptyListPattern(empty) && TryResolveOrdinaryCallTarget(tail, out var target)
                && ReadProjectedBitResult(body, input, false) is { } simple)
            {
                int nonempty = Label();
                owner.EmitNilTest(XRegisterTag, 0, nonempty);
                EmitRegisterTailTarget(tail with { Module = target }, 0);
                Mark(nonempty);
                EmitProjectedBitResult(simple);

                return true;
            }

            if (function.Clauses is not [
                { Guard: { } guard, Patterns: [Erlang.Pattern.Variable data], Body: var first },
                { Guard: null, Patterns: [Erlang.Pattern.List { Items: [var singleton], Tail: null }], Body: var fixedResult },
                {
                    Guard: { } listGuard, Patterns: [Erlang.Pattern.Variable list],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: var convert }, var output]
                    }
                }]
                || !DistinctBindings(list, result) || !IsDirectStateBif(guard, AutoImportNames.IsBinary, data.Name)
                || !IsDirectStateBif(listGuard, AutoImportNames.IsList, list.Name)
                || ReadProjectedBitResult(first, data, true) is not { } packed
                || ReadClosedTuplePatternLiteral(singleton) is not { } literal
                || !TryFoldSourceConstant(fixedResult, out var replacement)
                || ReadProjectionChain(convert, list.Name) is not { } calls
                || ReadRetainedCons(output, (result, XRegisterTag, 0), (list, YRegisterTag, 0)) is not { } cons)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int alternative = Label();
            int general = Label();
            owner.Op(IsBinary, LabelTag, alternative);
            owner.Operand(XRegisterTag, 0);
            EmitProjectedBitResult(packed);
            Mark(alternative);
            owner.Op(ExactEqualTest, LabelTag, general);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Term.List(literal));
            owner.EmitLiteralReturn(replacement);
            Mark(general);
            owner.Op(IsList, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitBranchFrame(1, 0);
            EmitProjectionChain(calls);
            EmitOwnedRecordHeap(ConsHeapWords * cons.Heads.Length, 1);
            EmitRetainedCons(cons);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
