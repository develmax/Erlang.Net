using System.Security.Cryptography;
using static Erlang.Tests.TarContractNames;

namespace Erlang.Tests;

internal static class TarBackendChecks
{
    private const string Refusal = "otp/tar-selection";
    private const string DirectCase = "otp/tar-after-map-managed";
    private const string ColdCase = "otp/tar-cold-managed-map-order";
    private const string MapCase = "otp/tar-map-managed";
    private const string LinkedMapCase = "otp/tar-map-linked";
    private const string LinkedAfterMap = "otp/tar-after-map-linked-errors";
    private const string OriginalCase = "otp/tar-linked-";

    private const string ManagedDenied = "otp/tar-readonly-managed";
    private const string LinkedDenied = "otp/tar-readonly-linked";

    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Refusal, DefaultAndManagedRefusals);
        test(ManagedDenied, () => TarContract.ReadOnly(Read(Fixture), null));
        test(LinkedDenied, () => TarContract.ReadOnly(Read(Fixture), Original));
        test(MapCase, () => TarContract.StandaloneMap(Read(TarContract.MapFixture), null));
        test(LinkedMapCase, () => TarContract.StandaloneMap(Read(TarContract.MapFixture), Original));
        test(ColdCase, () => TarContract.Cold(Read(Fixture), Read(TarContract.MapFixture), null));
        test(DirectCase, () => TarContract.AfterMap(Read(Fixture), Read(TarContract.MapFixture), null));
        test(LinkedAfterMap, () => TarContract.AfterMap(
            Read(Fixture),
            Read(TarContract.MapFixture),
            Original,
            TarContractPart.Parts[0]
        ));
        foreach (var part in TarContractPart.Parts)
            test(OriginalCase + part.Label, () => TarContract.Replay(Read(Fixture), Original, part));
    }

    private static byte[] Read(string suffix)
    {
        var assembly = typeof(TarBackendChecks).Assembly;
        var key = assembly.GetManifestResourceNames().Single(item => item.EndsWith(suffix, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(key)!;
        using var output = new MemoryStream();
        stream.CopyTo(output);

        return output.ToArray();
    }

    private static byte[] Original(string name)
    {
        var image = Read(name switch
        {
            Module => Image,
            Io => IoImage,
            Library or Formatter => Support + name + Extension,
            _ => ArchiveImages + name + Extension
        });
        TarContract.Require(Convert.ToHexString(SHA256.HashData(image)) == Images[name]);

        return image;
    }

    private static async Task DefaultAndManagedRefusals()
    {
        await using var vm = new ProcessRuntime();
        TarContract.Require(!vm.Modules.Exports.Any(item => item.Module == Module));
        await Refusals();
    }

    internal static async Task Refusals()
    {
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = true };
        var selection = new RuntimeLibrarySelection(OsContract.Selection(null));
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(selection, options, default);
        vm.AssertManagedOnly();
        TarContract.Require(!vm.Modules.Exports.Any(item => item.Module == Module));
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
        bool refused = false;
        try
        {
            _ = new RuntimeLibrarySelection(TarContract.Selection(null).Select(item =>
                item.Module == Io ? RuntimeModuleSelection.ManagedFileIoRequests() : item));
        }
        catch (ArgumentException)
        {
            refused = true;
        }
        TarContract.Require(refused);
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
