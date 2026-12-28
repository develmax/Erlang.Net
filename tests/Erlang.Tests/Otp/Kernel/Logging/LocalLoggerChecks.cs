using System.Security.Cryptography;
using static Erlang.Tests.LocalLoggerNames;
using static Erlang.Tests.LocalLoggerTranscript;

namespace Erlang.Tests;

internal static class LocalLoggerChecks
{
    internal const string Name = LocalLoggerNames.Name;

    internal static async Task Run()
    {
        var assembly = typeof(LocalLoggerChecks).Assembly;
        var key = assembly.GetManifestResourceNames().Single(item => item.EndsWith(Fixture, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(key)!;
        using var output = new MemoryStream();
        stream.CopyTo(output);
        _ = await Replay(output.ToArray());
    }

    internal static async Task<byte[]> Replay(byte[] fixture)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == Digest);
        var selection = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(Runtime),
            RuntimeModuleSelection.ManagedLocalLogger(),
            RuntimeModuleSelection.Managed(LocalLoggerNames.Lists),
            RuntimeModuleSelection.ManagedIoLibFormatScan(),
            RuntimeModuleSelection.ManagedIoLibScan(),
            RuntimeModuleSelection.Managed(Legacy, [Runtime, Logger, LocalLoggerNames.Library])
        ]);
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = true };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(selection, options, default);
        vm.AssertManagedOnly();
        Require(vm.LibrarySelection.Modules.All(item => item.Backend == RuntimeModuleBackend.Managed
            && item.RegistryImports.Count == 0 && item.InputSha256 == null));
        Require(!vm.Modules.HasExport(Logger, Server, 0));
        Term events = Nil.Value;
        await OsContract.Exercise(
            vm,
            async caller =>
        {
            async Task Call(string name, params Term[] args)
                => Require(await vm.Modules.Call(
                    caller,
                    Logger,
                    name,
                    args
                ) is Atom { Name: Ok });

            var handler = await Start(caller);
            var paths = Term.List(Term.String(BadPath), Term.String(Destination));
            Require(await vm.Modules.Call(
                caller,
                Legacy,
                Format,
                Term.String(Warning),
                paths
            ) is Atom { Name: Ok });
            await Call(Log, Term.A(Notice), Term.String(Hello));
            await Call(Log, Term.A(Info), Term.String(Silent));
            await Call(
                Log,
                Term.A(Error),
                Term.String(HelloFormat),
                Term.List(Term.A(AtomArgument))
            );
            await Call(
                Log,
                Term.A(Notice),
                Term.String(TextFormat),
                Term.List(Term.String(Hello)),
                Map(One, Term.I(2))
            );
            var location = Map(Mfa, Term.Tuple(Term.A(Archive), Term.A(CheckFunction), Term.I(1)));
            await Call(
                Log,
                Term.A(Error),
                Map(Key, Term.A(Value)),
                location
            );
            await Call(SetModule, Term.A(Archive), Term.A(None));
            await Call(
                Log,
                Term.A(Error),
                Map(Key, Term.A(Suppressed)),
                location
            );
            await Call(UnsetModule, Term.A(Archive));
            await Call(SetPrimary, Term.A(Level), Term.A(Error));
            await Call(Log, Term.A(Notice), Term.String(SuppressedPrimary));
            await Call(SetProcess, new MapTerm([new(Term.A(Extra), Term.A(Kept)), new(Term.A(One), Term.I(0))]));
            await Call(
                Log,
                Term.A(Error),
                Term.String(Letter),
                Map(One, Term.I(1))
            );
            await Call(UnsetProcess);
            await Call(
                SetHandler,
                Term.A(StreamId),
                Term.A(Level),
                Term.A(Critical)
            );
            await Call(Log, Term.A(Error), Term.String(SuppressedHandler));
            await Call(Log, Term.A(Critical), Term.String(Critical));
            await Call(Remove, Term.A(StreamId));
            await Call(Log, Term.A(Critical), Term.String(Missing));
            events = handler.Take();
        }
        );
        vm.AssertManagedOnly();
        var expected = ExternalTermFormat.Decode(fixture);
        if (!events.Equals(expected))
            throw new InvalidDataException($"{Failure} {expected} != {events}");
        Require(Cons.Items(events).Count() == Count);
        var encoded = ExternalTermFormat.Encode(events);
        Require(encoded.AsSpan().SequenceEqual(fixture));

        return encoded;
    }
}
