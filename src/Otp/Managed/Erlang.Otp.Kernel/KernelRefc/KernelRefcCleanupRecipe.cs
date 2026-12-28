namespace Erlang;

internal sealed record KernelRefcCleanupRecipe(RuntimeFunctionEntries Owner) : IRuntimeStoredFunctionRecipe
{
    // OTP 29.2.1 kernel_refc:handle_info/2 captures only the process being removed.
    // Preserve the fun identity visible in the maps:map/2 badmap stack.
    private const string Name = "-handle_info/2-fun-0-";
    private const string Fingerprint = "D0B445E87FCADB74BCC0755C4B886027";
    private const int Index = 0;
    private const int OldUnique = 109421103;
    private const int Pid = 0;

    public FunctionTerm Rebind(IReadOnlyList<Term> environment)
    {
        var identity = new LocalFunctionIdentity(
            Term.A(KernelRefcModule.Name),
            Term.A(Name),
            Index,
            OldUnique,
            new BitString(Convert.FromHexString(Fingerprint))
        );
        var function = new FunctionTerm(
            identity,
            2,
            environment,
            (execution, arguments) => KernelRefcModule.Cleanup(
                (ProcessContext)execution,
                arguments[0],
                arguments[1],
                environment[Pid]
            )
        );
        Owner.RegisterStoredSource(function, this);

        return function;
    }
}
