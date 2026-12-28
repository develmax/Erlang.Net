namespace Erlang;

internal sealed record ErtsInternalResumeRecipe(
    RuntimeFunctionEntries Owner,
    LocalFunctionIdentity Identity
) : IRuntimeStoredFunctionRecipe
{
    internal const string Function = "-breakpoint/4-fun-0-";
    private const int Target = 0;
    private const int Reference = 1;

    // OTP 29.2.1 erts_internal FunT and module fingerprint, verified against the pinned image.
    private const int LambdaIndex = 0;
    private const int OldUniqueness = 108683122;
    private const string Fingerprint = "CF4BEE55D1576D3AC9BEAC8B503AD2B3";

    internal static LocalFunctionIdentity PinnedIdentity() => new(
        Term.A(ErtsInternalContract.Module),
        Term.A(Function),
        LambdaIndex,
        OldUniqueness,
        new BitString(Convert.FromHexString(Fingerprint)),
        LambdaIndex
    );

    public FunctionTerm Rebind(IReadOnlyList<Term> environment)
    {
        var function = new FunctionTerm(
            Identity,
            0,
            environment,
            async (execution, _) =>
            {
                var context = (ProcessContext)execution;
                await context.Runtime.Modules.Call(
                    context,
                    ErlangModuleNames.Module,
                    ErtsInternalProtocol.Send,
                    environment[Target],
                    environment[Reference]
                );

                return Term.A(ErtsInternalProtocol.Ok);
            }
        );
        Owner.RegisterStoredSource(function, this);

        return function;
    }
}
