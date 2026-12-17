namespace Erlang;

internal static class BeamLiteralCallFailureProof
{
    private const int MaximumSteps = 1024;
    private const int MaximumDepth = 16;

    internal static bool Prove(
        BeamLinkedCode code,
        BeamLinkedFunction caller,
        int callPc,
        bool returnsIntoHandler
    )
    {
        var arguments = ReadArguments(code, caller, callPc);
        int target = (int)code.Instructions[callPc].Operands[1].Value;
        int remaining = MaximumSteps;
        if (arguments.Any(value => value is not null)
            && Fails(
                code,
                target,
                arguments,
                0,
                ref remaining
            ))
        {
            return true;
        }

        // OTP may omit the normal continuation of a protected call when
        // every invocation of its private enclosing function must fail.
        // A handler label alone never proves that precondition.
        return returnsIntoHandler && ClosedInputsFail(
            code,
            caller,
            callPc,
            target,
            ref remaining
        );
    }

    private static Term?[] ReadArguments(BeamLinkedCode code, BeamLinkedFunction caller, int callPc)
    {
        int arity = (int)code.Instructions[callPc].Operands[0].Value;
        // A failure can be determined by just one argument. A non-literal
        // write hides any earlier value, even when the argument stays unknown.
        var arguments = new Term?[arity];
        var assigned = new bool[arity];
        int needed = arity;
        for (int pc = callPc - 1; pc >= caller.FirstInstructionIndex && needed != 0; pc--)
        {
            BeamInstruction instruction = code.Instructions[pc];
            if (instruction.Definition.Name == BeamLinkNames.Line)
            {
                continue;
            }

            if (instruction.Definition.Name != BeamLinkNames.Move)
            {
                break;
            }

            BeamOperand destination = instruction.Operands[1];
            if (destination.Kind != BeamOperandParameters.X || destination.Value >= arity)
            {
                continue;
            }

            int index = (int)destination.Value;
            if (!assigned[index])
            {
                assigned[index] = true;
                needed--;
                arguments[index] = Literal(code, instruction.Operands[0]);
            }
        }

        return arguments;
    }

    private static bool ClosedInputsFail(
        BeamLinkedCode code,
        BeamLinkedFunction caller,
        int callPc,
        int target,
        ref int remaining
    )
    {
        if (code.Exports.Contains(caller) || code.OnLoadEntryLabel == caller.EntryLabel
            || code.Lambdas.Any(lambda => lambda.Label == caller.EntryLabel))
        {
            return false;
        }

        // Retain separate input vectors. Joining tuple sizes and
        // individual fields could invent a successful combination.
        bool incoming = false;
        foreach (var source in code.Functions)
        {
            for (int pc = source.FirstInstructionIndex; pc < source.EndInstructionIndex; pc++)
            {
                BeamInstruction instruction = code.Instructions[pc];
                var operands = instruction.Operands;
                if (instruction.Definition.Name is not (BeamRegisterNames.Call or BeamLinkNames.LocalCall or BeamGeneralOpcodeNames.LocalLast))
                {
                    // An internal branch back to the entry is another
                    // predecessor. Its argument vector is not known here.
                    if (source == caller && operands.Any(value => value.Kind == BeamOperandParameters.Label
                        && value.Value == caller.EntryLabel))
                    {
                        return false;
                    }

                    continue;
                }

                if (operands[1].Value != caller.EntryLabel)
                {
                    continue;
                }

                var input = ReadArguments(code, source, pc);
                if (input.Length != caller.Arity || !TransferToCall(
                    code,
                    caller,
                    callPc,
                    input,
                    out var values
                )
                    || !Fails(
                        code,
                        target,
                        values,
                        0,
                        ref remaining
                    ))
                {
                    return false;
                }

                incoming = true;
            }
        }

        return incoming;
    }

    private static bool TransferToCall(
        BeamLinkedCode code,
        BeamLinkedFunction caller,
        int callPc,
        Term?[] input,
        out Term?[] values
    )
    {
        values = new Term?[(int)code.Instructions[callPc].Operands[0].Value];
        var registers = new Dictionary<BeamOperand, Term?>();
        for (int index = 0; index < input.Length; index++)
        {
            registers[new(BeamOperandParameters.X, index)] = input[index];
        }

        for (int pc = caller.FirstInstructionIndex; pc < callPc; pc++)
        {
            BeamInstruction instruction = code.Instructions[pc];
            var operands = instruction.Operands;
            switch (instruction.Definition.Name)
            {
                case BeamLinkNames.Line:
                    break;
                case BeamLinkNames.Allocate:
                case BeamLinkNames.AllocateHeap:
                    registers = registers.Where(pair => pair.Key.Kind == BeamOperandParameters.X
                        && pair.Key.Value < operands[^1].Value).ToDictionary();
                    break;
                case BeamOnLoadNames.InitY:
                    foreach (var slot in operands.Skip(BeamFrameParameters.TupleCountPrefix))
                    {
                        registers.Remove(Register(slot));
                    }
                    break;
                case BeamTryNames.Install:
                    registers.Remove(Register(operands[0]));
                    break;
                case BeamLinkNames.Move:
                    registers[Register(operands[1])] = registers.GetValueOrDefault(Register(operands[0])) ?? Literal(code, operands[0]);
                    break;
                default:
                    return false;
            }
        }

        for (int index = 0; index < values.Length; index++)
        {
            values[index] = registers.GetValueOrDefault(new(BeamOperandParameters.X, index));
        }

        return true;
    }

    // Compact typed operands name the same storage as their untyped
    // aliases. A type-table index must never preserve a stale assignment.
    private static BeamOperand Register(BeamOperand operand) =>
        operand.TypeIndex.HasValue ? operand with { TypeIndex = null } : operand;

    private static Term? Literal(BeamLinkedCode code, BeamOperand operand) => operand.Kind switch
    {
        BeamOperandParameters.Integer => code.IntegerConstant(operand.Value),
        BeamOperandParameters.Atom => Term.A(code.Structure.Atoms[(int)operand.Value]!),
        BeamOperandParameters.Nil => Nil.Value,
        BeamOperandParameters.LiteralValue => code.Structure.Literals[(int)operand.Value],
        _ => null
    };

    internal static bool FailsWithLiterals(BeamLinkedCode code, BeamInstruction instruction)
    {
        var operands = instruction.Operands;

        return instruction.Definition.Name == BeamGeneralOpcodeNames.BinaryBif
            && IsElement(code, operands[1])
            && Literal(code, operands[2]) is { } index
            && Literal(code, operands[3]) is { } value
            && BeamReceivePureBifs.TryElement(index, value) is null;
    }

    private static bool IsElement(BeamLinkedCode code, BeamOperand operand)
    {
        BeamImport import = code.Structure.Imports[(int)operand.Value];

        return code.Structure.Atoms[import.ModuleAtomIndex] == ErlangModuleNames.Module
            && code.Structure.Atoms[import.FunctionAtomIndex] == ErlangModuleNames.Element
            && import.Arity == 2;
    }

    private static bool Fails(
        BeamLinkedCode code,
        int label,
        Term?[] arguments,
        int depth,
        ref int remaining
    )
    {
        if (depth >= MaximumDepth)
            return false;
        BeamLinkedFunction function = code.Functions.Single(value => value.EntryLabel == label);
        if (function.Arity != arguments.Length)
            return false;
        var registers = new Dictionary<BeamOperand, Term?>();
        for (int index = 0; index < arguments.Length; index++)
            registers[new(BeamOperandParameters.X, index)] = arguments[index];

        Term? Read(BeamOperand operand) => registers.GetValueOrDefault(Register(operand)) ?? Literal(code, operand);

        void InvalidateCallResult()
        {
            foreach (var register in registers.Keys.Where(value => value.Kind == BeamOperandParameters.X).ToArray())
            {
                registers.Remove(register);
            }
        }

        // A bounded proof over concrete immutable literals only. Unknown instructions,
        // predicates, values, returns and exhausted budgets never establish failure.
        // In particular, no guest code or external function runs during admission.
        int pc = function.FirstInstructionIndex;
        while (pc >= function.FirstInstructionIndex && pc < function.EndInstructionIndex && remaining-- > 0)
        {
            BeamInstruction instruction = code.Instructions[pc++];
            var operands = instruction.Operands;
            switch (instruction.Definition.Name)
            {
                case BeamLinkNames.Label:
                case BeamLinkNames.Line:
                case BeamLinkNames.HeapTest:
                    break;
                case BeamLinkNames.Allocate:
                case BeamLinkNames.AllocateHeap:
                    foreach (BeamOperand register in registers.Keys.Where(value => value.Kind == BeamOperandParameters.Y).ToArray())
                        registers.Remove(register);
                    break;
                case BeamOnLoadNames.InitY:
                    foreach (var slot in operands.Skip(BeamFrameParameters.TupleCountPrefix))
                    {
                        registers.Remove(Register(slot));
                    }
                    break;
                case BeamOnLoadNames.TupleElement:
                    if (Read(operands[0]) is not TupleTerm tuple || operands[1].Value >= tuple.Items.Count)
                    {
                        return false;
                    }

                    registers[Register(operands[2])] = tuple.Items[(int)operands[1].Value];
                    break;
                case BeamLinkNames.Move:
                    registers[Register(operands[1])] = Read(operands[0]);
                    break;
                case BeamGeneralOpcodeNames.GetList:
                    if (Read(operands[0]) is not Cons list)
                        return false;
                    registers[Register(operands[1])] = list.Head;
                    registers[Register(operands[2])] = list.Tail;
                    break;
                case BeamLinkNames.PutTuple:
                    // Forget a construction that cannot be represented by the
                    // literal domain, keeping unrelated registers and control flow.
                    registers.Remove(Register(operands[0]));
                    break;
                case BeamLinkNames.PutList:
                    registers[Register(operands[2])] = Read(operands[0]) is Term head && Read(operands[1]) is Term tail
                        ? new Cons(head, tail)
                        : null;
                    break;
                case BeamGeneralOpcodeNames.Jump:
                    if (operands[0].Value == function.InfoLabel)
                    {
                        return true;
                    }

                    pc = code.Labels[(int)operands[0].Value];
                    break;
                case BeamGeneralOpcodeNames.SelectValue:
                    if (Read(operands[0]) is not Term key)
                    {
                        return false;
                    }

                    BeamOperand destination = operands[1];
                    for (int choice = 3; choice < operands.Count; choice += 2)
                    {
                        if (Literal(code, operands[choice]) is not Term selected)
                        {
                            return false;
                        }

                        if (key.Equals(selected))
                        {
                            destination = operands[choice + 1];
                            break;
                        }
                    }
                    if (destination.Value == function.InfoLabel)
                    {
                        return true;
                    }

                    pc = code.Labels[(int)destination.Value];
                    break;
                case BeamGeneralOpcodeNames.BinaryBif:
                    if (!IsElement(code, operands[1])
                        || Read(operands[2]) is not Term field
                        || Read(operands[3]) is not Term tupleValue)
                    {
                        return false;
                    }

                    if (BeamReceivePureBifs.TryElement(field, tupleValue) is { } element)
                    {
                        registers[Register(operands[4])] = element;
                    }
                    else if (operands[0].Value.IsZero || operands[0].Value == function.InfoLabel)
                    {
                        return true;
                    }
                    else
                    {
                        pc = code.Labels[(int)operands[0].Value];
                    }
                    break;
                case BeamLinkNames.IntegerTest:
                case BeamGeneralOpcodeNames.BinaryTest:
                case BeamGeneralOpcodeNames.TupleTest:
                case BeamGeneralOpcodeNames.TupleArity:
                case BeamOnLoadNames.TaggedTupleTest:
                case BeamGeneralOpcodeNames.NonemptyListTest:
                case BeamGeneralOpcodeNames.NilTest:
                case BeamLinkNames.EqualityTest:
                    Term? value = Read(operands[1]);
                    if (value is null)
                        return false;
                    bool succeeds;
                    if (instruction.Definition.Name == BeamLinkNames.IntegerTest)
                    {
                        succeeds = value is Integer;
                    }
                    else if (instruction.Definition.Name == BeamGeneralOpcodeNames.BinaryTest)
                    {
                        succeeds = value is BitString bits && bits.BitLength % BeamBinaryNames.BitsPerByte == 0;
                    }
                    else if (instruction.Definition.Name == BeamGeneralOpcodeNames.TupleTest)
                    {
                        succeeds = value is TupleTerm;
                    }
                    else if (instruction.Definition.Name is BeamGeneralOpcodeNames.TupleArity or BeamOnLoadNames.TaggedTupleTest)
                    {
                        succeeds = value is TupleTerm fields && fields.Items.Count == operands[2].Value
                            && (instruction.Definition.Name != BeamOnLoadNames.TaggedTupleTest
                                || fields.Items.Count > 0 && fields.Items[0].Equals(Read(operands[3])));
                    }
                    else if (instruction.Definition.Name == BeamLinkNames.EqualityTest)
                    {
                        Term? other = Read(operands[2]);
                        if (other is null)
                            return false;
                        succeeds = value.Equals(other);
                    }
                    else
                        succeeds = instruction.Definition.Name == BeamGeneralOpcodeNames.NilTest ? value is Nil : value is Cons;
                    if (!succeeds)
                    {
                        if (operands[0].Value == function.InfoLabel)
                            return true;
                        pc = code.Labels[(int)operands[0].Value];
                    }
                    break;
                case BeamOnLoadNames.BadMatch:
                case BeamGeneralOpcodeNames.CaseEnd:
                case BeamGeneralOpcodeNames.IfEnd:
                    return true;
                case BeamLinkNames.ExternalTailCall:
                case BeamOnLoadNames.ExternalLast:
                    return BeamNoReturnAnalysis.Import(code, (int)operands[1].Value);
                case BeamLinkNames.ExternalCall:
                    if (BeamNoReturnAnalysis.Import(code, (int)operands[1].Value))
                    {
                        return true;
                    }

                    InvalidateCallResult();
                    break;
                case BeamRegisterNames.Call:
                case BeamGeneralOpcodeNames.LocalLast:
                case BeamLinkNames.LocalCall:
                    int arity = (int)operands[0].Value;
                    Term?[] next = Enumerable.Range(0, arity).Select(index => Read(new(BeamOperandParameters.X, index))).ToArray();
                    bool fails = Fails(
                        code,
                        (int)operands[1].Value,
                        next,
                        depth + 1,
                        ref remaining
                    );
                    if (fails || instruction.Definition.Name != BeamRegisterNames.Call)
                    {
                        return fails;
                    }

                    // If the callee throws, this path already cannot return.
                    // If it succeeds, only Y values survive and X0 is unknown.
                    InvalidateCallResult();
                    break;
                default:
                    return false;
            }
        }

        return false;
    }
}
