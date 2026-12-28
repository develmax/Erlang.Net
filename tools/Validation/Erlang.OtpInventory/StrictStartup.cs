using Erlang;

internal sealed record StrictStartup(bool Available, string[] Modules)
{
    private const string ManagedOnly = "ManagedOnly";
    private const string Assertion = "AssertManagedOnly";
    private const string FirstViolation = "FirstManagedOnlyViolation";

    // Keep the pre-policy baseline measurable. A partial API surface or a failed
    // strict startup must fail the inventory instead of falling back to ordinary mode.
    internal static async Task<StrictStartup> Check(
        RuntimeLibrarySelection selection,
        bool fileServer,
        IReadOnlyList<StartupProfile.Choice> observations
    )
    {
        var option = typeof(RuntimeLibraryStartupOptions).GetProperty(ManagedOnly);
        var enabled = typeof(ProcessRuntime).GetProperty(ManagedOnly);
        var assert = typeof(ProcessRuntime).GetMethod(Assertion, Type.EmptyTypes);
        var violation = typeof(ProcessRuntime).GetProperty(FirstViolation);
        if (option is null && enabled is null && assert is null && violation is null)
            return new(false, []);
        if (option is null || enabled is null || assert is null || violation is null)
            throw new InvalidDataException(InventoryDiagnostics.StartupImage);

        var options = new RuntimeLibraryStartupOptions { StartLocalFileServer = fileServer };
        option.SetValue(options, true);
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(selection, options, CancellationToken.None);
        if (enabled.GetValue(runtime) is not true || violation.GetValue(runtime) is not null)
            throw new InvalidDataException(InventoryDiagnostics.StartupImage);
        var modules = runtime.LibrarySelection.Modules;
        var expected = observations.ToDictionary(row => row.Module, StringComparer.Ordinal);
        if (modules.Count != selection.Modules.Count || modules.Count != expected.Count)
            throw new InvalidDataException(InventoryDiagnostics.StartupImage);
        foreach (var module in modules)
        {
            if (!expected.TryGetValue(module.Module, out var normal))
                throw new InvalidDataException(InventoryDiagnostics.StartupImage);
            var strict = RegistrationCapture.Observe(runtime, module, normal.Requires);
            if (!strict.Exports.SequenceEqual(normal.Exports)
                || !strict.Native.SequenceEqual(normal.Native)
                || !strict.Assemblies.SequenceEqual(normal.Assemblies))
                throw new InvalidDataException(InventoryDiagnostics.StartupExports);
        }
        assert.Invoke(runtime, null);

        return new(true, InventoryModel.Sorted(modules.Select(row => row.Module)));
    }
}
