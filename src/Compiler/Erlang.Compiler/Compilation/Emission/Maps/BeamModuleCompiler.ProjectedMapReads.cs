using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedMapReads(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || !owner.CoreMapCallsEnabled || recursiveClosure is not null || function.IsInlineFailure
                || owner.receiveScratchRegisters is not null || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: { } guard, Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Tuple tuple, Value: Expr.Call { Arguments: [var arg] } producer } match,
                    Expr.Call result]
                    }
                } row]
                || function.Arity == 0 || !IndependentVariables(row.Patterns.Concat(tuple.Items))
                || !TryFoldSourceConstant(arg, out var key) || !TryResolveOrdinaryCallTarget(producer, out _))
                return false;

            var parameters = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            var tests = FoldConjuncts(guard).ToArray();
            if (!DistinctBindings(parameters) || tests.Length != parameters.Length)
                return false;

            var guards = new List<(byte Opcode, int Type)>();
            for (int i = 0; i < tests.Length; i++)
            {
                if (IsUnaryEntryTest(tests[i], AutoImportNames.IsAtom, parameters[i]))
                    guards.Add((IsAtom, AtomTypeBits));
                else if (IsUnaryEntryTest(tests[i], AutoImportNames.IsInteger, parameters[i]))
                    guards.Add((IsInteger, IntegerTypeBits));
                else
                    return false;
            }

            var path = new List<(int Slot, int Type, Term? Default)>();
            Expr cursor = result;
            while (cursor is Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable index, var map, ..] } get)
            {
                int input = Array.FindIndex(parameters, item => item.Name == index.Name);
                if (input < 0)
                    return false;

                Term? absent = null;
                if (get is { Module: MapModuleNames.Module, Function: MapModuleNames.Get, Arguments: [_, _, var fallback] })
                {
                    if (!TryFoldSourceConstant(fallback, out absent))
                        return false;
                }
                else if (get.Arguments.Count != 2 || path.Count != 0
                    || !(get is { Module: MapModuleNames.Module, Function: MapModuleNames.Get }
                        || get.Function == ErlangModuleNames.MapGet && owner.ResolvesErlangBif(get)))
                    return false;

                path.Add((parameters.Length - input - 1, guards[input].Type, absent));
                cursor = map;
            }

            if (cursor is not Expr.Variable root || path.Count == 0 || path.Count > 1 && path[0].Default is null)
                return false;

            int projection = Array.FindIndex(tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray(),
                field => !IsWildcard(field) && field.Name == root.Name);
            if (projection < 0)
                return false;

            path.Reverse();
            int frame = parameters.Length;
            for (int i = 0; i < frame; i++)
                EmitProjectionTest(guards[i].Opcode, i, failure);

            EmitFrameAllocation(frame, frame);
            for (int i = frame - 1; i >= 0; i--)
                SaveOutgoingX(i, frame - 1 - i);

            owner.EmitConstant(key, 0);
            var at = EmitBranchCall(producer, location);
            int rejected = Label();
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                tuple.Items.Count,
                rejected
            );
            owner.EmitTuplePart(0, projection, 0);
            int bad = 0;
            for (int i = 0; i < path.Count; i++)
            {
                var (slot, type, fallback) = path[i];
                if (fallback is null)
                {
                    owner.EmitCallLine(result, at);
                    owner.Op(BifTwo, LabelTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.MapGet, 2));
                    owner.EmitTypedRegister(slot, type, registerTag: YRegisterTag);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                    owner.EmitFrameReturn(frame);
                    continue;
                }

                int missing = Label();
                int next = i + 1 == path.Count ? 0 : Label();
                if (bad == 0)
                    bad = Label();

                EmitMapTypeTest(0, bad);
                owner.Op(GetMapElements, LabelTag, missing);
                owner.EmitTypedRegister(0, MapTypeBits);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.EmitTypedRegister(slot, type, registerTag: YRegisterTag);
                owner.Operand(XRegisterTag, 0);
                if (next == 0)
                    owner.EmitFrameReturn(frame);
                else
                    owner.Op(Jump, LabelTag, next);

                Mark(missing);
                owner.EmitConstant(fallback, 0);
                if (next == 0)
                    owner.EmitFrameReturn(frame);
                else
                    Mark(next);
            }

            if (bad != 0)
            {
                Mark(bad);
                EmitBadMapTuple(0);
                owner.EmitLine(default);
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));
                owner.Operand(BeamWire.UnsignedTag, frame);
            }

            EmitBinaryDetailBadMatch(rejected, match, producer);

            return true;
        }
    }
}
