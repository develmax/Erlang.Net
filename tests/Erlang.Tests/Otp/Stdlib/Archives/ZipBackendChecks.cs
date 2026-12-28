using System.Security.Cryptography;
using static Erlang.Tests.ZipContractNames;

namespace Erlang.Tests;

internal static class ZipBackendChecks
{
    private const string Refusal = "otp/zip-selection";
    private const string DirectCase = "otp/zip-managed";
    private const string OriginalCase = "otp/zip-linked-";

    private const string ManagedLifecycle = "otp/zip-lifecycle-managed";
    private const string LinkedLifecycle = "otp/zip-lifecycle-linked";
    private const string LinkedFiles = "otp/zip-files-linked";
    private const string ManagedDenied = "otp/zip-readonly-managed";
    private const string LinkedDenied = "otp/zip-readonly-linked";

    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Refusal, DefaultAndManagedRefusals);
        test(
            ManagedLifecycle,
            () => ZipContract.Lifecycle(
                Read(Fixture),
                Read(ZipLifecycleNames.Fixture),
                Read(ZipLifecycleNames.Events),
                null
            )
        );
        test(
            LinkedLifecycle,
            () => ZipContract.Lifecycle(
                Read(Fixture),
                Read(ZipLifecycleNames.Fixture),
                Read(ZipLifecycleNames.Events),
                Original,
                false
            )
        );
        test(
            LinkedFiles,
            () => ZipContract.Lifecycle(
                Read(Fixture),
                Read(ZipLifecycleNames.Fixture),
                Read(ZipLifecycleNames.Events),
                Original,
                true
            )
        );
        test(ManagedDenied, () => ZipContract.CheckReadOnly(Read(Fixture), null));
        test(LinkedDenied, () => ZipContract.CheckReadOnly(Read(Fixture), Original));
        test(DirectCase, () => ZipContract.Replay(Read(Fixture), null));
        foreach (var part in ZipContractPart.Parts)
            test(OriginalCase + part.Label, () => ZipContract.Replay(Read(Fixture), Original, part));
    }

    private static byte[] Read(string suffix)
    {
        var assembly = typeof(ZipBackendChecks).Assembly;
        var key = assembly.GetManifestResourceNames().Single(item => item.EndsWith(suffix, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(key)!;
        using var output = new MemoryStream();
        stream.CopyTo(output);

        return output.ToArray();
    }

    private static byte[] Original(string name)
    {
        var image = Read(name == Module ? Image : name == Io ? IoImage : Support + name + Extension);
        ZipContract.Require(Convert.ToHexString(SHA256.HashData(image)) == Images[name]);

        return image;
    }

    private static async Task DefaultAndManagedRefusals()
    {
        await using var vm = new ProcessRuntime();
        ZipContract.Require(!vm.Modules.Exports.Any(item => item.Module == Module));
        await Refusals();
    }

    internal static async Task Refusals()
    {
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = true };
        var selection = new RuntimeLibrarySelection(OsContract.Selection(null));
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(selection, options, default);
        vm.AssertManagedOnly();
        ZipContract.Require(!vm.Modules.Exports.Any(item => item.Module == Module));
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
            _ = new RuntimeLibrarySelection(ZipContract.Selection(null).Select(item =>
                item.Module == Io ? RuntimeModuleSelection.ManagedFileIoRequests() : item));
        }
        catch (ArgumentException)
        {
            refused = true;
        }
        ZipContract.Require(refused);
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
