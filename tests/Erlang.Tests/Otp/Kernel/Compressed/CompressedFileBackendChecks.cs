using System.Security.Cryptography;
using static Erlang.Tests.CompressedFileNames;
using Source = Erlang.Tests.LocalFileContractNames;

namespace Erlang.Tests;

internal static class CompressedFileBackendChecks
{
    private const string Prefix = "otp/compressed-file-";
    private const string Refusal = Prefix + "selection";
    private const string Direct = Prefix + "managed";
    private const string Original = Prefix + "linked";
    private const string Owner = Prefix + "managed-owner";
    private const string OriginalOwner = Prefix + "linked-owner";
    private const string Control = Prefix + "managed-control";
    private const string OriginalControl = Prefix + "linked-control";

    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Refusal, DefaultAndManagedRefusals);
        test(Direct, () => CompressedFileContract.Replay(Read(Fixture), null));
        test(Original, () => CompressedFileContract.Replay(Read(Fixture), Image));
        test(Owner, () => CompressedFileContract.Lifetime(Read(CompressedFileContract.LifecycleFixture), null));
        test(OriginalOwner, () => CompressedFileContract.Lifetime(Read(CompressedFileContract.LifecycleFixture), Image));
        test(Control, () => CompressedFileContract.Control(Read(CompressedFileContract.ControlFixture), null));
        test(OriginalControl, () => CompressedFileContract.Control(Read(CompressedFileContract.ControlFixture), Image));
    }

    private static byte[] Read(string suffix)
    {
        var assembly = typeof(CompressedFileBackendChecks).Assembly;
        var resource = assembly.GetManifestResourceNames().Single(item => item.EndsWith(suffix, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var output = new MemoryStream();
        stream.CopyTo(output);

        return output.ToArray();
    }

    private static byte[] Image(string module)
    {
        var bytes = Read(Source.ImageRoot + module + Source.ImageEnd);
        string hash = module switch
        {
            Module or Deflate or Inflate => Images[module],
            DelayedFileNames.Module => DelayedFileNames.ImageHash,
            _ => Source.Images[module]
        };
        CompressedFileContract.Require(Convert.ToHexString(SHA256.HashData(bytes)) == hash);

        return bytes;
    }

    private static async Task DefaultAndManagedRefusals()
    {
        await using var vm = new ProcessRuntime();
        CompressedFileContract.Require(!vm.Modules.Exports.Any(item => Images.ContainsKey(item.Module)));
        await Refusals();
    }

    internal static async Task Refusals()
    {
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = true };
        var selection = new RuntimeLibrarySelection(LocalFileContract.Selection(null));
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(selection, options, default);
        vm.AssertManagedOnly();
        CompressedFileContract.Require(!vm.Modules.Exports.Any(item => Images.ContainsKey(item.Module)));
        await CompressedFileContract.ReadOnly();
        foreach (var (module, required) in Dependencies)
        {
            foreach (var item in required)
            {
                try
                {
                    _ = RuntimeModuleSelection.Managed(module, required.Where(value => value != item));
                }
                catch (ArgumentException)
                {
                    continue;
                }
                throw new InvalidDataException(Failure);
            }
            try
            {
                _ = new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(module, required)]);
            }
            catch (ArgumentException)
            {
                continue;
            }
            throw new InvalidDataException(Failure);
        }
    }
}
