using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // beam_core_to_ssa:get_match/2 allocates the projections with
        // new_vars/3, which prepends fresh names. Thus entry arguments
        // precede the projected fields in the ordered free-variable set,
        // and the extracted fields appear in reverse pattern order.
        private bool TryEmitProjectedThunkEntry(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || parentFunction is null || function.Clauses is not [
                {
                    Guard: null, Patterns: var parameters,
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result,
                            Value: Expr.Call
                            {
                                Arguments: [Expr.Fun
                                {
                                    SelfName: null, Clauses: [
                                        { Guard: null, Patterns.Count: 0 }]
                                } thunk]
                            } invoke
                        },
                            Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable output] }]
                    }
                }]
                || result.Name != output.Name || !TryResolveOrdinaryCallTarget(invoke, out var module))
            {
                return false;
            }

            int selected = -1;
            var order = new Dictionary<string, int>(StringComparer.Ordinal);
            var registers = new Dictionary<string, int>(StringComparer.Ordinal);
            Erlang.Pattern.Variable[] fields = [];
            for (int i = 0; i < parameters.Count; i++)
            {
                if (parameters[i] is Erlang.Pattern.Variable arg && !IsWildcard(arg) && registers.TryAdd(arg.Name, i))
                {
                    order.Add(arg.Name, order.Count);
                }
                else if (selected < 0 && parameters[i] is Erlang.Pattern.Tuple { Items.Count: >= 2 } row
                    && row.Items.All(field => field is Erlang.Pattern.Variable))
                {
                    selected = i;
                    fields = row.Items.Cast<Erlang.Pattern.Variable>().ToArray();
                }
                else
                {
                    return false;
                }
            }

            if (selected < 0 || parameters.Count + fields.Length - 1 > FirstReservedXRegister)
            {
                return false;
            }

            for (int i = fields.Length - 1; i >= 0; i--)
            {
                int register = i == fields.Length - 1 ? selected : parameters.Count + i;
                if (IsWildcard(fields[i]) || !registers.TryAdd(fields[i].Name, register))
                {
                    return false;
                }

                order.Add(fields[i].Name, order.Count);
            }

            if (!DistinctBindings(result) || registers.ContainsKey(result.Name) || registers.Count > BeamWire.MaximumArity
                || ClosureCaptures.Capture(thunk, registers.ToDictionary(entry => entry.Key, _ => (Term)Nil.Value, StringComparer.Ordinal))
                    .Count != registers.Count)
            {
                return false;
            }

            owner.EmitTupleCheck(selected, fields.Length, owner.nextLabel - 2);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
            owner.EmitClosureHeap(registers.Count, parameters.Count, 1);
            for (int i = 0; i < fields.Length; i++)
            {
                owner.EmitTuplePart(selected, i, registers[fields[i].Name]);
            }

            var previous = entryCaptureOrder;
            entryCaptureOrder = order;
            try
            {
                EmitGeneralClosure(thunk, heapChecked: true, captureRegisters: registers);
            }
            finally
            {
                entryCaptureOrder = previous;
            }

            EmitBranchCall(invoke with { Module = module }, location);
            EmitTaggedRegisterResult(tag);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitCheckedCatchValue(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input], Guard: { } guard,
                    Body: Expr.Case
                    {
                        Value: Expr.Catch { Operand: var conversion },
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Tuple tuple], Body: var fallback },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable same }]
                    }
                } row]
                || !DistinctBindings(input, other) || same.Name != other.Name
                || ReadEntryTypeGuard(row, guard) is not { } test
                || !HasTupleTag(tuple, out var tag) || !tuple.Items.Skip(1).All(IsEffectWildcard)
                || ReadProjectionChain(conversion, input.Name) is not { } chain
                || !TryFoldSourceConstant(fallback, out var replacement))
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int caught = Label();
            int keep = Label();
            owner.Op(test.Opcode, LabelTag, failure);
            owner.Operand(XRegisterTag, test.Register);
            EmitFrameAllocation(1, 1);
            EnterCatch(0, caught);
            EmitProjectionChain(chain);
            EndCatch(0, caught);
            owner.EmitRecordTest(
                keep,
                XRegisterTag,
                0,
                tag,
                tuple.Items.Count
            );
            owner.EmitConstant(replacement, 0);
            owner.EmitFrameReturn(1);
            Mark(keep);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
