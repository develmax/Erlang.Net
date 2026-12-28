using System.Security.Cryptography;
using static Erlang.Tests.RamFileContractNames;
using Source = Erlang.Tests.LocalFileContractNames;

namespace Erlang.Tests;

internal static class RamFileBackendChecks
{
    private const string Prefix = "otp/ram-file-";
    private const string Refusal = Prefix + "selection";
    private const string Direct = Prefix + "managed";
    private const string Original = Prefix + "linked";
    private const string Owner = Prefix + "managed-owner";
    private const string OriginalOwner = Prefix + "linked-owner";
    private const string Sparse = Prefix + "managed-sparse";
    private const string OriginalSparse = Prefix + "linked-sparse";

    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Refusal, DefaultAndManagedRefusals);
        test(Direct, () => RamFileContract.Replay(Read(Fixture), null));
        test(Original, () => RamFileContract.Replay(Read(Fixture), Image()));
        test(Owner, () => RamFileContract.Lifetime(Read(RamFileContract.LifecycleFixture), null));
        test(OriginalOwner, () => RamFileContract.Lifetime(Read(RamFileContract.LifecycleFixture), Image()));
        test(Sparse, () => RamFileContract.SparseReplies(null));
        test(OriginalSparse, () => RamFileContract.SparseReplies(Image()));
    }

    private static byte[] Read(string suffix)
    {
        var assembly = typeof(RamFileBackendChecks).Assembly;
        var resource = assembly.GetManifestResourceNames().Single(item => item.EndsWith(suffix, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var output = new MemoryStream();
        stream.CopyTo(output);

        return output.ToArray();
    }

    private static byte[] Image()
    {
        var bytes = Read(Source.ImageRoot + Module + Source.ImageEnd);
        RamFileContract.Require(Convert.ToHexString(SHA256.HashData(bytes)) == ImageHash);

        return bytes;
    }

    private static async Task DefaultAndManagedRefusals()
    {
        await using var vm = new ProcessRuntime();
        RamFileContract.Require(!vm.Modules.Exports.Any(item => item.Module == Module));
        RamFileContract.Admission(vm, false);
        await Refusals();
    }

    internal static async Task Refusals()
    {
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = true };
        var selection = new RuntimeLibrarySelection(OsContract.Selection(null));
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(selection, options, default);
        vm.AssertManagedOnly();
        RamFileContract.Require(!vm.Modules.Exports.Any(item => item.Module == Module));
        RamFileContract.Admission(vm, false);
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
