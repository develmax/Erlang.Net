namespace Erlang;

internal static partial class BeamRegisterInterpreter
{
    // This is the actual selected entry, not a second catalogue of parsed opcodes.
    // Every external/local-function entry uses this exact delegate below.
    private static readonly BeamEngineBinding? engine = ResolveEngine();
    private static readonly BeamExecutionHandler432? executionHandler432 = engine?.Execute;

    private static BeamEngineBinding? ResolveEngine()
    {
        Type? provider = Type.GetType("Erlang.BeamEngineProvider, Erlang.Runtime.Beam", throwOnError: false);
        if (provider is null) return null;

        return ((IBeamEngineProvider)Activator.CreateInstance(provider)!).Bind();
    }

    private static ValueTask<Term> Dispatch432(
        ProcessContext context,
        BeamLinkedCode code,
        BeamLinkedFunction function,
        IReadOnlyList<Term> arguments,
        IReadOnlyList<Term> environment,
        BeamExecutionIdentity execution,
        SourceCodeAdmissionKind admission,
        long? budget,
        LocalFunctionInvocation? invocation = null,
        SourceCodeLease? admittedLease647 = null
    )
        => (executionHandler432 ?? throw new NotSupportedException("BEAM execution requires Erlang.Net.Runtime.Beam."))(
            context,
            code,
            function,
            arguments,
            environment,
            execution,
            admission,
            budget,
            invocation,
            admittedLease647
        );

    internal static Term ActiveInstructions432()
    {
        DebugCodeProfile? profile = ManagedDebugCodeProfile427;
        if (executionHandler432 is null || profile is null || !executionHandler432.Method.Equals(profile.Entry))
            throw new NotSupportedException(DebugDispatchNames.Profile);

        return Cons.From(new[] { Term.String(executionHandler432.Method.Name) });
    }
}
