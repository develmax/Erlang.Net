using Erlang;

internal static class StartupBoundaryAudit
{
    private const string Caller = "otp_update_probe";
    private const string Missing = "otp_update_missing";

    internal static async Task<int> Run(string fixture)
    {
        RuntimeModuleSelection Image(string name, params string[] dependencies)
            => RuntimeModuleSelection.BeamWithRegistryImports(name, File.ReadAllBytes(fixture + "." + name), dependencies);

        foreach (var choices in new[]
        {
            new[] { Image("init") },
            new[] { Image(Caller), Image(Missing) },
            new[] { Image(Caller, Missing), Image(Missing) }
        })
        {
            try
            {
                await using var invalid = await ProcessRuntime.CreateAsync(new RuntimeLibrarySelection(choices), RuntimeNativePrimitives.InternalScalars413, CancellationToken.None);

                return 1;
            }
            catch (InvalidOperationException error) when (choices.Length == 1
                ? error.InnerException is InvalidDataException
                : error.Message.Contains(Caller, StringComparison.Ordinal) && error.Message.Contains(Missing, StringComparison.Ordinal))
            {
                Console.WriteLine(error.Message);
            }
        }

        await using var runtime = await ProcessRuntime.CreateAsync(new RuntimeLibrarySelection([Image(Caller)]), RuntimeNativePrimitives.InternalScalars413, CancellationToken.None);
        if (!runtime.LibrarySelection.Modules.Single().RegistryImports.Contains(Missing))
            return 1;

        bool undefined = false;
        var check = runtime.Spawn(async caller =>
        {
            try
            {
                return await runtime.Modules.Call(caller, Caller, "probe");
            }
            catch (ErlangException error) when (error.Reason is Atom { Name: "undef" })
            {
                undefined = true;

                return error.Reason;
            }
        });
        var reason = await check.Completion.WaitAsync(TimeSpan.FromSeconds(30));
        Console.WriteLine(reason);

        return undefined && reason is Atom { Name: "normal" } ? 0 : 1;
    }
}
