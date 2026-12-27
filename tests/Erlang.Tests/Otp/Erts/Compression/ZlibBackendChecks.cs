using static Erlang.Tests.ZlibContractNames;

namespace Erlang.Tests;

internal static class ZlibBackendChecks
{
    private const string Prefix = "otp/zlib-";
    private const string Selected = Prefix + "managed";
    private const string Owner = Prefix + "managed-transfer";
    private const string Refused = Prefix + "selection";

    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Selected, () => ZlibContract.Replay(Read(Fixture)));
        test(Owner, () => ZlibContract.Lifetime(Read(LifetimeFixture)));
        test(Refused, DefaultAndManagedRefusals);
    }

    private static byte[] Read(string suffix)
    {
        var assembly = typeof(ZlibBackendChecks).Assembly;
        string name = assembly.GetManifestResourceNames().Single(item => item.EndsWith(suffix, StringComparison.Ordinal));
        using var input = assembly.GetManifestResourceStream(name)!;
        using var output = new MemoryStream();
        input.CopyTo(output);

        return output.ToArray();
    }

    private static async Task DefaultAndManagedRefusals()
    {
        await using var vm = new ProcessRuntime();
        ZlibContract.Require(!vm.Modules.Exports.Any(item => item.Module == Module));
        await Refusals();
    }

    internal static async Task Refusals()
    {
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = true };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(Runtime)]), options, default);
        vm.AssertManagedOnly();
        ZlibContract.Require(!vm.Modules.Exports.Any(item => item.Module == Module));
        try
        {
            _ = RuntimeModuleSelection.Managed(Module);
        }
        catch (ArgumentException)
        {
            try
            {
                _ = new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(Module, [Runtime])]);
            }
            catch (ArgumentException)
            {
                return;
            }
        }
        throw new InvalidDataException(Failure);
    }
}
