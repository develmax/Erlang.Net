namespace Erlang;

internal delegate ValueTask<Term> BeamExecutionHandler(
    ProcessContext context,
    BeamLinkedCode code,
    BeamLinkedFunction function,
    IReadOnlyList<Term> arguments,
    IReadOnlyList<Term> environment,
    BeamExecutionIdentity execution,
    SourceCodeAdmissionKind admission,
    long? budget,
    LocalFunctionInvocation? invocation,
    SourceCodeLease? admittedLease
);
