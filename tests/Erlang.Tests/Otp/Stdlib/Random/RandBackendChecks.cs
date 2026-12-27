using System.Security.Cryptography;
using static Erlang.Tests.RandContractNames;

namespace Erlang.Tests;

internal static class RandBackendChecks
{
    private const string Prefix = "otp/rand-";
    private const string ManagedCase = Prefix + "managed";
    private const string OriginalCase = Prefix + "linked-";
    private const string ManagedTransfer = Prefix + "managed-transfer";
    private const string OriginalTransfer = Prefix + "linked-transfer";
    private const string ManagedInterrupt = Prefix + "managed-interrupt";
    private const string OriginalInterrupt = Prefix + "linked-interrupt";
    private const string ManagedGuest = Prefix + "guest-managed";
    private const string OriginalGuest = Prefix + "guest-linked";
    private const string Refusal = Prefix + "selection";
    private const string FileRoot = "Erlang.Tests.LocalFiles.";
    private const string ImageRoot = "Erlang.Tests.Rand.";
    private const string ImageSuffix = ".beam";

    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Refusal, Refusals);
        test(ManagedCase, () => RandContract.Replay(Read(Fixture), null));
        foreach (var part in RandContractPart.Parts)
            test(OriginalCase + part.Label, () => RandContract.Replay(Read(Fixture), Image, part));
        test(ManagedTransfer, () => RandContract.Lifetime(Read(RandContract.LifetimeFixture), null));
        test(OriginalTransfer, () => RandContract.Lifetime(Read(RandContract.LifetimeFixture), Image));
        test(ManagedInterrupt, () => RandContract.Interrupt(Read(RandContract.InterruptFixture), null));
        test(OriginalInterrupt, () => RandContract.Interrupt(Read(RandContract.InterruptFixture), Image));
        test(ManagedGuest, () => Guest(null));
        test(OriginalGuest, () => Guest(Image));
    }

    private static async Task Guest(Func<string, byte[]>? image)
    {
        var callerImage = Read(GuestModule + ImageSuffix);
        var expected = Read(GuestFixture);
        RandContract.Require(Convert.ToHexString(SHA256.HashData(callerImage)) == GuestBeamDigest);
        RandContract.Require(Convert.ToHexString(SHA256.HashData(expected)) == GuestResultDigest);
        var modules = RandContract.Selection(image).ToList();
        modules.Add(RuntimeModuleSelection.Beam(GuestModule, callerImage, [Runtime, Module]));
        await using var vm = await ProcessRuntime.CreateAsync(new RuntimeLibrarySelection(modules));
        var choice = vm.LibrarySelection.Modules.Single(item => item.Module == Module);
        RandContract.Require(choice.Backend == (image == null ? RuntimeModuleBackend.Managed : RuntimeModuleBackend.Beam)
            && choice.RegistryImports.Count == 0 && choice.InputSha256 == (image == null ? null : Images[Module]));
        var guest = vm.LibrarySelection.Modules.Single(item => item.Module == GuestModule);
        RandContract.Require(guest.Backend == RuntimeModuleBackend.Beam && guest.RegistryImports.Count == 0
            && guest.InputSha256 == GuestBeamDigest);
        await RandContract.Exercise(
            vm,
            async caller =>
        {
            var result = await vm.Modules.Call(caller, GuestModule, GuestRun);
            RandContract.Require(ExternalTermFormat.Encode(result).SequenceEqual(expected));
        }
        );
    }

    private static byte[] Read(string suffix)
    {
        var assembly = typeof(RandBackendChecks).Assembly;
        string name = assembly.GetManifestResourceNames().Single(resource => resource.EndsWith(suffix, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var output = new MemoryStream();
        stream.CopyTo(output);

        return output.ToArray();
    }

    private static byte[] Image(string module)
    {
        var bytes = Read((module == Io ? FileRoot : ImageRoot) + module + ImageSuffix);
        RandContract.Require(Convert.ToHexString(SHA256.HashData(bytes)) == Images[module]);

        return bytes;
    }

    private static async Task Refusals()
    {
        await using var vm = new ProcessRuntime();
        RandContract.Require(!vm.Modules.Exports.Any(item => item.Module == Module));
        string[] dependencies = [Runtime, Lists, MathApi];
        foreach (var missing in dependencies)
        {
            try
            {
                _ = RuntimeModuleSelection.Managed(Module, dependencies.Where(item => item != missing));
            }
            catch (ArgumentException)
            {
                continue;
            }
            throw new InvalidDataException(Failure);
        }
        try
        {
            _ = new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(Module, dependencies)]);
        }
        catch (ArgumentException)
        {
            return;
        }
        throw new InvalidDataException(Failure);
    }
}
