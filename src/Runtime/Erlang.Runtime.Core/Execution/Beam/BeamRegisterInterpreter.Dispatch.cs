namespace Erlang;

internal static partial class BeamRegisterInterpreter
{
    // This is the actual selected entry, not a second catalogue of parsed opcodes.
    // Every external/local-function entry uses this exact delegate below.
    private static readonly BeamEngineBinding? engine = ResolveEngine();
    private static readonly BeamExecutionHandler? executionHandler = engine?.Execute;

    private static BeamEngineBinding? ResolveEngine()
    {
        Type? provider = Type.GetType("Erlang.BeamEngineProvider, Erlang.Runtime.Beam", throwOnError: false);
        if (provider is null) return null;

        return ((IBeamEngineProvider)Activator.CreateInstance(provider)!).Bind();
    }

    private static ValueTask<Term> DispatchBeam(
        ProcessContext context,
        BeamLinkedCode code,
        BeamLinkedFunction function,
        IReadOnlyList<Term> arguments,
        IReadOnlyList<Term> environment,
        BeamExecutionIdentity execution,
        SourceCodeAdmissionKind admission,
        long? budget,
        LocalFunctionInvocation? invocation = null,
        SourceCodeLease? admittedLease = null
    )
    {
        // Covers private images, local functions, callbacks and indirect registry entries.
        context.Runtime.RequireMixedExecution(
            ManagedOnlyDiagnostics.Execute,
            function.Module,
            function.Name,
            function.Arity
        );

        return (executionHandler ?? throw new NotSupportedException("BEAM execution requires Erlang.Net.Runtime.Beam."))(
            context,
            code,
            function,
            arguments,
            environment,
            execution,
            admission,
            budget,
            invocation,
            admittedLease
        );
    }

    internal static Term ActiveInstructions()
    {
        DebugCodeProfile? profile = ManagedDebugCodeProfile;
        if (executionHandler is null || profile is null || !executionHandler.Method.Equals(profile.Entry))
            throw new NotSupportedException(DebugDispatchNames.Profile);

        return Cons.From(new[] { Term.String(executionHandler.Method.Name) });
    }
}
