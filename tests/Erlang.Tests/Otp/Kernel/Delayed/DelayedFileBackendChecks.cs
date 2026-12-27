using System.Security.Cryptography;
using static Erlang.Tests.DelayedFileNames;
using Source = Erlang.Tests.LocalFileContractNames;

namespace Erlang.Tests;

internal static class DelayedFileBackendChecks
{
    private const string Prefix = "otp/delayed-file-";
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
        test(Direct, () => DelayedFileContract.Replay(Read(Fixture), null));
        test(Original, () => DelayedFileContract.Replay(Read(Fixture), Image));
        test(Owner, () => DelayedFileContract.Lifetime(Read(DelayedFileContract.LifecycleFixture), null));
        test(OriginalOwner, () => DelayedFileContract.Lifetime(Read(DelayedFileContract.LifecycleFixture), Image));
        test(Control, () => DelayedFileContract.Control(Read(DelayedFileContract.ControlFixture), null));
        test(OriginalControl, () => DelayedFileContract.Control(Read(DelayedFileContract.ControlFixture), Image));
    }

    private static byte[] Read(string suffix)
    {
        var assembly = typeof(DelayedFileBackendChecks).Assembly;
        var resource = assembly.GetManifestResourceNames().Single(item => item.EndsWith(suffix, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var output = new MemoryStream();
        stream.CopyTo(output);

        return output.ToArray();
    }

    private static byte[] Image(string module)
    {
        var bytes = Read(Source.ImageRoot + module + Source.ImageEnd);
        string hash = module == Module ? ImageHash : Source.Images[module];
        DelayedFileContract.Require(Convert.ToHexString(SHA256.HashData(bytes)) == hash);

        return bytes;
    }

    private static async Task DefaultAndManagedRefusals()
    {
        await using var vm = new ProcessRuntime();
        DelayedFileContract.Require(!vm.Modules.Exports.Any(item => item.Module == Module));
        await Refusals();
    }

    internal static async Task Refusals()
    {
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = true };
        var selection = new RuntimeLibrarySelection(LocalFileContract.Selection(null));
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(selection, options, default);
        vm.AssertManagedOnly();
        DelayedFileContract.Require(!vm.Modules.Exports.Any(item => item.Module == Module));
        foreach (var item in Dependencies)
        {
            try
            {
                _ = RuntimeModuleSelection.Managed(Module, Dependencies.Where(value => value != item));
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
