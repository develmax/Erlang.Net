using Erlang;

internal sealed record StrictStartup(bool Available, string[] Modules)
{
    private const string ManagedOnly = "ManagedOnly";
    private const string Assertion = "AssertManagedOnly";
    private const string FirstViolation = "FirstManagedOnlyViolation";

    // Keep the pre-policy baseline measurable. A partial API surface or a failed
    // strict startup must fail the inventory instead of falling back to ordinary mode.
    internal static async Task<StrictStartup> Check(RuntimeLibrarySelection selection)
    {
        var option = typeof(RuntimeLibraryStartupOptions).GetProperty(ManagedOnly);
        var enabled = typeof(ProcessRuntime).GetProperty(ManagedOnly);
        var assert = typeof(ProcessRuntime).GetMethod(Assertion, Type.EmptyTypes);
        var violation = typeof(ProcessRuntime).GetProperty(FirstViolation);
        if (option is null && enabled is null && assert is null && violation is null)
            return new(false, []);
        if (option is null || enabled is null || assert is null || violation is null)
            throw new InvalidDataException(InventoryDiagnostics.StartupImage);

        var options = new RuntimeLibraryStartupOptions();
        option.SetValue(options, true);
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(selection, options, CancellationToken.None);
        if (enabled.GetValue(runtime) is not true || violation.GetValue(runtime) is not null)
            throw new InvalidDataException(InventoryDiagnostics.StartupImage);
        var modules = runtime.LibrarySelection.Modules;
        if (modules.Count != selection.Modules.Count || modules.Any(row => row.Backend != RuntimeModuleBackend.Managed
            || row.RegistryImports.Count != 0 || row.InputSha256 is not null))
            throw new InvalidDataException(InventoryDiagnostics.StartupImage);
        foreach (var module in modules)
        {
            if (module.Exports.Any(f => runtime.Modules.SourceOwner(module.Module, f.Name, f.Arity) is not null))
                throw new InvalidDataException(InventoryDiagnostics.UnexpectedOwner);
        }
        assert.Invoke(runtime, null);

        return new(true, InventoryModel.Sorted(modules.Select(row => row.Module)));
    }
}
