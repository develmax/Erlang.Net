using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? AnnotateBuiltinComparisonResults(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled
            || !atoms.TryGetValue(ErlangModuleNames.Module, out int erlang))
        {
            return null;
        }

        int node = atoms.GetValueOrDefault(AutoImportNames.Node);
        int self = atoms.GetValueOrDefault(AutoImportNames.Self);
        int makeRef = atoms.GetValueOrDefault(AutoImportNames.MakeRef);
        var resultTypes = new Dictionary<int, int>();
        AddResult(node, 0, AtomTypeBits);
        AddResult(node, 1, AtomTypeBits);
        AddResult(self, 0, PidTypeBits);
        AddResult(makeRef, 0, ReferenceTypeBits);
        if (resultTypes.Count == 0 || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        int equality = ReadImport(atoms.GetValueOrDefault(ErlangOperators.ExactEqual), 2);
        int inequality = ReadImport(atoms.GetValueOrDefault(ErlangOperators.ExactNotEqual), 2);
        var facts = new Dictionary<(string Kind, int Register), int>();
        using var output = new MemoryStream(code.Length);
        int copied = 0;
        foreach (BeamInstruction instruction in body)
        {
            byte opcode = instruction.Definition.Opcode;
            var operands = instruction.Operands;
            int first = opcode switch
            {
                ExactEqualTest or ExactNotEqualTest => 1,
                BifTwo when operands[1].Value == equality || operands[1].Value == inequality => 2,
                _ => -1
            };
            if (first >= 0)
            {
                Annotate(first);
                Annotate(first + 1);
            }

            // Failure destinations and frame entries start a new proof. A
            // guarded BIF writes its result on successful fall-through only.
            switch (opcode)
            {
                case Move:
                    Set(operands[1], Read(operands[0]));
                    break;
                case BifZero:
                case BifOne:
                    Set(operands[^1], resultTypes.GetValueOrDefault((int)operands[opcode == BifZero ? 0 : 1].Value));
                    break;
                case LocalCall:
                case ExternalCall:
                case DynamicApply:
                case CallFun:
                case CallFunTyped:
                    ForgetX(0);
                    if (opcode == ExternalCall)
                    {
                        Set(new(BeamOperandParameters.X, 0), resultTypes.GetValueOrDefault((int)operands[1].Value));
                    }
                    break;
                case TestHeap:
                    ForgetX((int)operands[^1].Value);
                    break;
                case InitYRegisters:
                    foreach (BeamOperand cleared in operands.Skip(1))
                    {
                        Set(cleared, 0);
                    }
                    break;
                case GetList:
                    Set(operands[1], 0);
                    Set(operands[2], 0);
                    break;
                case Line:
                    break;
                default:
                    int destination = StackWriteOperand(instruction);
                    if (destination >= 0)
                    {
                        Set(operands[destination], 0);
                    }
                    else if (!IsEntryFramePredicate(opcode))
                    {
                        facts.Clear();
                    }
                    break;
            }

            void Annotate(int position)
            {
                BeamOperand input = operands[position];
                if (input.TypeIndex is null && Read(input) is int type && type != 0)
                {
                    copied = AnnotateRegisterInput(
                        code,
                        output,
                        copied,
                        instruction,
                        position,
                        type
                    );
                }
            }
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();

        int ReadImport(int member, int arity) =>
            imports.TryGetValue((erlang, member, arity), out int import) ? emittedImports?[import] ?? import : -1;

        void AddResult(int member, int arity, int type)
        {
            int import = ReadImport(member, arity);
            if (import >= 0)
            {
                resultTypes.Add(import, type);
            }
        }

        int Read(BeamOperand operand) => IsSwapRegister(operand)
            ? facts.GetValueOrDefault((operand.Kind, (int)operand.Value)) : 0;

        void Set(BeamOperand operand, int type)
        {
            var key = (operand.Kind, (int)operand.Value);
            if (type == 0)
            {
                facts.Remove(key);
            }
            else
            {
                facts[key] = type;
            }
        }

        void ForgetX(int first)
        {
            foreach (var key in facts.Keys.Where(key => key.Kind == BeamOperandParameters.X && key.Register >= first).ToArray())
            {
                facts.Remove(key);
            }
        }
    }
}
