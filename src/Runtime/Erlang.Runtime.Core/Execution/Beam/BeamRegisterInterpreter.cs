namespace Erlang;

internal static partial class BeamRegisterInterpreter
{
    public static ValueTask<Term> Execute(
        ProcessContext context,
        BeamLinkedCode code,
        string name,
        IReadOnlyList<Term> arguments,
        long? diagnosticInstructionBudget = null
    )
        => Execute(
            context,
            code,
            name,
            arguments,
            new(new ModuleCodeImage(code.Structure.Atoms[1]!), code),
            diagnosticInstructionBudget
        );

    internal static ValueTask<Term> Execute(
        ProcessContext context,
        BeamLinkedCode code,
        string name,
        IReadOnlyList<Term> arguments,
        BeamExecutionIdentity execution,
        long? diagnosticInstructionBudget = null
    )
    {
        BeamLinkedFunction function = code.Exports.SingleOrDefault(value => value.Name == name && value.Arity == arguments.Count)
            ?? throw new InvalidDataException(BeamModuleDiagnostics.MissingExport);

        return ExecuteLocal(
            context,
            code,
            function,
            arguments,
            Array.Empty<Term>(),
            execution,
            diagnosticInstructionBudget
        );
    }

    internal static ValueTask<Term> ExecuteLocal(
        ProcessContext context,
        BeamLinkedCode code,
        BeamLinkedFunction function,
        IReadOnlyList<Term> arguments,
        IReadOnlyList<Term> environment,
        long? diagnosticInstructionBudget = null
    )
        => ExecuteLocal(
            context,
            code,
            function,
            arguments,
            environment,
            new(new ModuleCodeImage(code.Structure.Atoms[1]!), code),
            diagnosticInstructionBudget
        );

    internal static ValueTask<Term> ExecuteLocal(
        ProcessContext context,
        BeamLinkedCode code,
        BeamLinkedFunction function,
        IReadOnlyList<Term> arguments,
        IReadOnlyList<Term> environment,
        BeamExecutionIdentity execution,
        long? diagnosticInstructionBudget = null
    )
        => Dispatch432(
            context,
            code,
            function,
            arguments,
            environment,
            execution,
            SourceCodeAdmissionKind.Continuation,
            diagnosticInstructionBudget
        );

    internal static ValueTask<Term> ExecuteFunction(
        ProcessContext context,
        BeamLinkedCode code,
        BeamLinkedFunction function,
        IReadOnlyList<Term> arguments,
        IReadOnlyList<Term> environment,
        BeamExecutionIdentity execution,
        long? diagnosticInstructionBudget = null,
        LocalFunctionInvocation? invocation = null,
        SourceCodeLease? admittedLease647 = null
    )
        => Dispatch432(
            context,
            code,
            function,
            arguments,
            environment,
            execution,
            SourceCodeAdmissionKind.Function,
            diagnosticInstructionBudget,
            invocation,
            admittedLease647
        );

    internal static Term Read(BeamLinkedCode code, BeamRegisterState registers, BeamOperand operand) => operand.Kind switch
    {
        BeamOperandParameters.X => registers.Read((int)operand.Value),
        BeamOperandParameters.Y => registers.ReadY((int)operand.Value),
        BeamOperandParameters.Integer => code.IntegerConstant(operand.Value),
        BeamOperandParameters.Atom => Term.A(code.Structure.Atoms[(int)operand.Value]!),
        BeamOperandParameters.Nil => Nil.Value,
        BeamOperandParameters.LiteralValue => code.Structure.Literals[(int)operand.Value],
        _ => throw new NotSupportedException(BeamRegisterNames.Unsupported)
    };
}
