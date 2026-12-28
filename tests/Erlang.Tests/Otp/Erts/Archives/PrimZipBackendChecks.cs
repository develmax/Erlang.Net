using System.Security.Cryptography;
using static Erlang.Tests.PrimZipContractNames;

namespace Erlang.Tests;

internal static class PrimZipBackendChecks
{
    private const string Refusal = "otp/prim-zip-selection";
    private const string DirectCase = "otp/prim-zip-managed";
    private const string OriginalCase = "otp/prim-zip-linked";

    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Refusal, DefaultAndManagedRefusals);
        test(DirectCase, () => PrimZipContract.Replay(Read(Fixture), null));
        test(OriginalCase, () => PrimZipContract.Replay(Read(Fixture), Original()));
    }

    private static byte[] Read(string suffix)
    {
        var assembly = typeof(PrimZipBackendChecks).Assembly;
        var key = assembly.GetManifestResourceNames().Single(item => item.EndsWith(suffix, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(key)!;
        using var output = new MemoryStream();
        stream.CopyTo(output);

        return output.ToArray();
    }

    private static byte[] Original()
    {
        var image = Read(Image);
        PrimZipContract.Require(Convert.ToHexString(SHA256.HashData(image)) == ImageHash);

        return image;
    }

    private static async Task DefaultAndManagedRefusals()
    {
        await using var vm = new ProcessRuntime();
        PrimZipContract.Require(!vm.Modules.Exports.Any(item => item.Module == Module));
        await Refusals();
    }

    internal static async Task Refusals()
    {
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = true };
        var selection = new RuntimeLibrarySelection(OsContract.Selection(null));
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(selection, options, default);
        vm.AssertManagedOnly();
        PrimZipContract.Require(!vm.Modules.Exports.Any(item => item.Module == Module));
        foreach (var dependency in Dependencies)
        {
            try
            {
                _ = RuntimeModuleSelection.Managed(Module, Dependencies.Where(item => item != dependency));
            }
            catch (ArgumentException)
            {
                continue;
            }
            throw new InvalidDataException(Failure);
        }
        try
        {
            _ = new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(Module, Dependencies)]);
        }
        catch (ArgumentException)
        {
            return;
        }
        throw new InvalidDataException(Failure);
    }
}
