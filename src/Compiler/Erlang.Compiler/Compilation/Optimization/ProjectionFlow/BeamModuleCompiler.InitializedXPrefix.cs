using System.Numerics;
using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class BeamProjectionFlow
    {
        internal bool ProvesInitializedXPrefix(
            int entry,
            int use,
            int previousLive,
            int live
        )
        {
            if (entry <= 0 || use <= entry || live > FirstReservedXRegister
                || body[entry - 1] is not { Definition.Opcode: FunctionInfo, Operands: [_, _, var arity] }
                || predecessors[entry].Any(predecessor => predecessor >= entry))
            {
                return false;
            }

            var pending = new Stack<(int Index, BigInteger Required)>();
            var seen = new Dictionary<int, BigInteger>();
            pending.Push((use, XRegisterPrefix(live) & ~XRegisterPrefix(previousLive)));
            while (pending.TryPop(out var state))
            {
                var (index, required) = state;
                BigInteger tested = seen.GetValueOrDefault(index);
                required &= ~tested;
                if (required.IsZero)
                {
                    continue;
                }

                seen[index] = tested | required;
                if (index == entry)
                {
                    if (!(required & ~XRegisterPrefix((int)arity.Value)).IsZero)
                    {
                        return false;
                    }

                    continue;
                }

                if (predecessors[index].Count == 0)
                {
                    return false;
                }

                foreach (int predecessor in predecessors[index])
                {
                    if (predecessor < entry || predecessor >= index
                        || ReadEarlierXRequirements(body[predecessor], required) is not { } earlier)
                    {
                        return false;
                    }

                    pending.Push((predecessor, earlier));
                }
            }

            return true;
        }

        private static BigInteger? ReadEarlierXRequirements(BeamInstruction instruction, BigInteger required)
        {
            byte opcode = instruction.Definition.Opcode;
            if (opcode is LocalCall or ExternalCall or DynamicApply)
            {
                return (required >> 1).IsZero ? BigInteger.Zero : null;
            }

            if (opcode is Allocate or AllocateHeap or TestHeap)
            {
                // A collection invalidates X registers outside its declared root prefix.
                int live = (int)instruction.Operands[^1].Value;

                return (required & ~XRegisterPrefix(live)).IsZero ? required : null;
            }

            if (opcode is Move or GetTupleElement or GetHead or GetTail or GetList or PutList or PutTuple)
            {
                int destination = StackAllocationDestination(instruction);
                required = RemoveXRequirement(required, instruction.Operands[destination]);
                if (opcode == GetList)
                {
                    required = RemoveXRequirement(required, instruction.Operands[2]);
                }

                return required;
            }

            return opcode is Label or Line or InitYRegisters or Jump or SelectValue or SelectTupleArity
                || IsEntryFramePredicate(opcode) ? required : null;
        }

        private static BigInteger RemoveXRequirement(BigInteger required, BeamOperand destination) =>
            destination.Kind == BeamOperandParameters.X
                ? required & ~(BigInteger.One << (int)destination.Value) : required;

        private static BigInteger XRegisterPrefix(int count) => (BigInteger.One << count) - BigInteger.One;
    }
}
