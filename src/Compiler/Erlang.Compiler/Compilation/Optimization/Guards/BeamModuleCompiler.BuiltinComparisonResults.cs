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
        var arithmeticImports = new HashSet<int>();
        if (code.Span.Contains(IsLess) || code.Span.Contains(IsGreaterOrEqual))
        {
            AddArithmetic(ErlangOperators.Plus);
            AddArithmetic(ErlangOperators.Minus);
            AddArithmetic(ErlangOperators.Multiply);
        }

        if (resultTypes.Count == 0 && arithmeticImports.Count == 0
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        int equality = ReadImport(atoms.GetValueOrDefault(ErlangOperators.ExactEqual), 2);
        int inequality = ReadImport(atoms.GetValueOrDefault(ErlangOperators.ExactNotEqual), 2);
        var facts = new Dictionary<(string Kind, int Register), int>();
        using var output = new MemoryStream(code.Length);
        int copied = 0;
        var arithmeticComparisons = arithmeticImports.Count == 0
            ? [] : ReadProvenArithmeticComparisons(body, arithmeticImports);
        for (int index = 0; index < body.Count; index++)
        {
            BeamInstruction instruction = body[index];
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

            if (arithmeticComparisons.TryGetValue(index, out int arithmeticOperand))
            {
                copied = AnnotateRegisterInput(
                    code,
                    output,
                    copied,
                    instruction,
                    arithmeticOperand,
                    NumberTypeBits
                );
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

        void AddArithmetic(string name)
        {
            int import = ReadImport(atoms.GetValueOrDefault(name), 2);
            if (import >= 0)
            {
                arithmeticImports.Add(import);
            }
        }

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

    private static Dictionary<int, int> ReadProvenArithmeticComparisons(
        IReadOnlyList<BeamInstruction> body,
        HashSet<int> arithmeticImports
    )
    {
        var comparisons = new Dictionary<int, int>();
        BeamProjectionFlow? flow = null;
        for (int index = 0; index < body.Count; index++)
        {
            var arithmetic = body[index];
            if (!IsOrdinaryBinaryBif(arithmetic, arithmeticImports))
            {
                continue;
            }

            var inputs = arithmetic.Operands;
            BeamOperand destination = inputs[^1];
            // Mixed arithmetic proves both surviving inputs and its result on success.
            // X registers outside the GC root prefix have no value after the operation.
            int live = (int)inputs[1].Value;
            int comparison = SkipLines(index + 1);
            while (comparison < body.Count && body[comparison] is
                {
                    Definition.Opcode: IsLess or IsGreaterOrEqual,
                    Operands: [var failure, var left, var right]
                })
            {
                bool leftProven = IsKnownNumber(left);
                bool rightProven = IsKnownNumber(right);
                if (leftProven == rightProven)
                {
                    break;
                }

                comparisons.TryAdd(comparison, leftProven ? 1 : 2);
                // An ordered test leaves both inputs untouched on failure.
                // A shared target requires a join of all incoming facts.
                flow ??= new BeamProjectionFlow(body);
                if (failure.Kind != BeamOperandParameters.Label
                    || !flow.TryGetSingleForwardTarget(comparison, (int)failure.Value, out int target))
                {
                    break;
                }

                comparison = SkipLines(target + 1);
            }

            bool IsKnownNumber(BeamOperand operand)
            {
                if (operand.TypeIndex.HasValue || operand.Kind is not (BeamOperandParameters.X or BeamOperandParameters.Y))
                {
                    return false;
                }

                return SameProjectionRegister(operand, destination)
                    || (operand.Kind == BeamOperandParameters.Y || operand.Value < live)
                    && (SameProjectionRegister(operand, inputs[3]) || SameProjectionRegister(operand, inputs[4]));
            }
        }

        return comparisons;

        int SkipLines(int index)
        {
            while (index < body.Count && body[index].Definition.Opcode == Line)
            {
                index++;
            }

            return index;
        }
    }
}
