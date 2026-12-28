using System.Security.Cryptography;
using static Erlang.Term;
using static Erlang.Tests.InitProtocolNames;
using static Erlang.Tests.StartupEnvironmentNames;

namespace Erlang.Tests;

internal static class InitProtocolChecks
{
    private static byte[] Read(string resource, string digest)
    {
        var owner = typeof(InitProtocolChecks).Assembly;
        using var source = owner.GetManifestResourceStream(resource) ?? throw new InvalidDataException(resource);
        using var output = new MemoryStream();
        source.CopyTo(output);
        var bytes = output.ToArray();
        OsContract.Require(Convert.ToHexString(SHA256.HashData(bytes)) == digest);

        return bytes;
    }

    private static async ValueTask<Term> Receive(ProcessContext caller)
    {
        var response = await caller.ReceiveAsync(item => item is TupleTerm { Items: [Atom { Name: Init }, _] } reply ? reply : null);

        return response!.Items[1];
    }

    private static void Send(ProcessContext caller, Term request)
        => caller.Runtime.Send(caller.Runtime.InitializationPid, Term.Tuple(caller.Self, request));

    private static async Task Fence(ProcessContext caller)
    {
        // One sender and one receiver preserve request and reply order. The
        // status response exposes any unexpected reply without a sleep.
        Send(caller, A(Status));
        OsContract.Require((await Receive(caller)).Equals(Term.Tuple(A(Started), A(Started))));
    }

    internal static async Task Boundaries()
    {
        foreach (var (choice, count) in new (RuntimeModuleSelection?, int)[]
        {
            (null, 0),
            (RuntimeModuleSelection.Managed(Init, [Runtime]), 1),
            (RuntimeModuleSelection.ManagedInitArguments(), 2),
            (RuntimeModuleSelection.ManagedLoaderInit(), 4),
            (RuntimeModuleSelection.ManagedCodeLoaderInit(), 6)
        })
        {
            var runtime = RuntimeModuleSelection.Managed(Runtime);
            var profile = new RuntimeLibrarySelection(choice == null ? [runtime] : [runtime, choice]);
            await using var vm = await ProcessRuntime.CreateWithOptionsAsync(
                profile,
                new RuntimeLibraryStartupOptions { ManagedOnly = true },
                default
            );
            vm.AssertManagedOnly();
            var selected = vm.LibrarySelection.Modules.SingleOrDefault(module => module.Module == Init);
            OsContract.Require(choice == null ? selected == null
                : selected is { Backend: RuntimeModuleBackend.Managed, InputSha256: null, RegistryImports.Count: 0 });
            bool all = count >= 2;
            OsContract.Require((selected?.Exports.Count ?? 0) == count && vm.Modules.HasExport(Init, Flags, 0) == all);
            OsContract.Require(!vm.Modules.HasExport(Init, Plain, 0));
            await OsContract.Exercise(
                vm,
                async caller =>
            {
                if (!all) Send(caller, A(Flags));
                Send(caller, A(Plain));
                await Fence(caller);
                if (all)
                {
                    var expected = await vm.Modules.Call(caller, Init, Flags);
                    Send(caller, A(Flags));
                    OsContract.Require(expected.Equals(await Receive(caller)));
                    await Fence(caller);
                }
            }
            );
            vm.AssertManagedOnly();
        }
    }

    internal static async Task Original()
    {
        var image = Read(Image, ImageHash);
        var fixture = Read(Fixture, FixtureHash);
        var startup = new RuntimeLibrarySelection(
        [
            RuntimeModuleSelection.Managed(Runtime),
            RuntimeModuleSelection.Managed(Lists),
            RuntimeModuleSelection.BeamWithRegistryImports(Init, image, [Runtime, Lists])
        ]);
        try
        {
            await using var forbidden = await ProcessRuntime.CreateWithOptionsAsync(
                startup,
                new RuntimeLibraryStartupOptions { ManagedOnly = true },
                default
            );
            throw new InvalidDataException(Failure);
        }
        catch (ManagedOnlyViolationException error) when (error.Module == Init)
        {
        }

        await using var vm = await ProcessRuntime.CreateAsync(startup);
        var module = vm.LibrarySelection.Modules.Single(item => item.Module == Init);
        OsContract.Require(module.Backend == RuntimeModuleBackend.Beam && module.InputSha256 == ImageHash
            && module.RegistryImports.Count > 0 && module.Dependencies.Select(item => item.Module).ToHashSet().SetEquals([Runtime, Lists]));
        OsContract.Require(vm.WhereIs(Init)?.Equals(vm.InitializationPid) == true);
        await Task.WhenAll(
            OsContract.Exercise(vm, caller => Replay(caller, fixture, messages: true)),
            OsContract.Exercise(vm, caller => Replay(caller, fixture, messages: false))
        );
        OsContract.Require(vm.IsAlive(vm.InitializationPid));
    }

    private static async Task Replay(ProcessContext caller, byte[] packet, bool messages)
    {
        var vm = caller.Runtime;
        var observations = new List<Term>();
        foreach (var row in Cons.Items(ExternalTermFormat.Decode(packet)).Cast<TupleTerm>())
        {
            var request = row.Items[0];
            Term result;
            if (messages)
            {
                Send(caller, request);
                result = await Receive(caller);
            }
            else
            {
                result = request switch
                {
                    Atom { Name: Flags or Plain } method => await vm.Modules.Call(caller, Init, method.Name),
                    TupleTerm { Items: [Atom { Name: Argument }, var key] } => await vm.Modules.Call(
                        caller,
                        Init,
                        Argument,
                        key
                    ),
                    _ => throw new InvalidDataException(Failure)
                };
            }
            OsContract.Require(row.Items[1].Equals(result));
            observations.Add(Term.Tuple(request, result));
        }
        OsContract.Require(observations.Count == Count
            && packet.SequenceEqual(ExternalTermFormat.Encode(Cons.From(observations))));
        await Fence(caller);
    }
}
