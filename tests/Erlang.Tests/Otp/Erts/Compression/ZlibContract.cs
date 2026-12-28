using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using static Erlang.Tests.ZlibContractNames;

namespace Erlang.Tests;

internal static partial class ZlibContract
{
    internal static void Require(bool condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!condition) throw new InvalidDataException($"{Failure} at line {line}");
    }

    internal static async Task<ProcessRuntime> Create()
    {
        var selection = new RuntimeLibrarySelection(
        [
            RuntimeModuleSelection.Managed(Runtime),
            RuntimeModuleSelection.Managed(Module, [Runtime])
        ]);
        var vm = await ProcessRuntime.CreateWithOptionsAsync(selection, new RuntimeLibraryStartupOptions { ManagedOnly = true }, default);
        vm.AssertManagedOnly();
        Require(vm.LibrarySelection.Modules.All(item => item.Backend == RuntimeModuleBackend.Managed
            && item.RegistryImports.Count == 0 && item.InputSha256 == null));
        Require(!vm.LibrarySelection.Modules.Single(item => item.Module == Module).Exports.Any(item => item.Name == Loader));

        return vm;
    }

    internal static async Task Exercise(ProcessRuntime vm, Func<ProcessContext, Task> body)
    {
        Exception? failure = null;
        var actor = vm.Spawn(async caller =>
        {
            try
            {
                await body(caller);
            }
            catch (Exception error)
            {
                failure = error;
            }

            return Nil.Value;
        });
        var reason = await actor.Completion.WaitAsync(TimeSpan.FromSeconds(WorkerSeconds));
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
        Require(reason is Atom { Name: Normal });
    }

    private static async ValueTask<Term> Attempt(ProcessContext caller, string function, params Term[] arguments)
    {
        try
        {
            var result = await caller.Runtime.Modules.Call(
                caller,
                Module,
                function,
                arguments
            );
            if (function != Open) return result;
            Require(result is ReferenceTerm);
            Require(await caller.Runtime.Modules.Call(
                caller,
                Module,
                Close,
                result
            ) is Atom { Name: Ok });

            return Term.A(StreamResult);
        }
        catch (ErlangException error)
        {
            return Term.Tuple(Term.A(ExceptionTag), Term.A(error.ExceptionClass), error.Reason);
        }
    }

    // The Windows fixture checks every byte. On Unix the gzip OS field must
    // carry the Unix identifier, while the rest of each member stays exact.
    private static Term Platform(Term data)
    {
        if (OperatingSystem.IsWindows()) return data;
        if (data is Cons list)
        {
            return new Cons(Platform(list.Head), list.Tail);
        }
        if (data is BitString binary)
        {
            var bytes = binary.ToArray();
            if (bytes.Length > GzipOsIndex && bytes[0] == MagicFirst && bytes[1] == MagicSecond)
            {
                Require(bytes[GzipOsIndex] == UnixOs);
                bytes[GzipOsIndex] = WindowsOs;

                return new BitString(bytes);
            }
        }

        return data;
    }

    internal static async Task<byte[]> Replay(byte[] fixture)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == Digest);
        var data = (TupleTerm)ExternalTermFormat.Decode(fixture);
        var signatures = Cons.Items(data.Items[0]).Cast<TupleTerm>()
            .Select(row => (((Atom)row.Items[0]).Name, (int)((Integer)row.Items[1]).Value)).ToHashSet();
        await using var vm = await Create();
        var choice = vm.LibrarySelection.Modules.Single(item => item.Module == Module);
        Require(signatures.Count == Exports);
        Require(signatures.SetEquals(choice.Exports.Where(entry => entry.Name != Metadata).Select(entry => (entry.Name, entry.Arity))));
        var groups = new List<Term>();
        var failures = new List<string>();
        int count = 0;
        foreach (TupleTerm group in Cons.Items(data.Items[1]))
        {
            await Exercise(
                vm,
                async caller =>
            {
                var stream = await vm.Modules.Call(caller, Module, Open);
                var items = new List<Term>();
                foreach (TupleTerm step in Cons.Items(group.Items[1]))
                {
                    string function = ((Atom)step.Items[0]).Name;
                    var args = Cons.Items(step.Items[1]).Select(item => item switch
                    {
                        Atom { Name: SelfMarker } => caller.Self,
                        Atom { Name: StreamMarker } => stream,
                        _ => item
                    }).ToArray();
                    var result = await Attempt(caller, function, args);
                    if (function is Gzip or Deflate) result = Platform(result);
                    if (!result.Equals(step.Items[2])) failures.Add($"{group.Items[0]} {items.Count} {function}/{args.Length}");
                    items.Add(Term.Tuple(step.Items[0], step.Items[1], result));
                    count++;
                }
                var close = await Attempt(caller, Close, stream);
                Require(close is Atom { Name: Ok } or TupleTerm { Items: [_, _, Atom { Name: NotInitialized }] });
                groups.Add(Term.Tuple(group.Items[0], Cons.From(items)));
            }
            );
        }
        var bytes = ExternalTermFormat.Encode(Term.Tuple(data.Items[0], Cons.From(groups)));
        if (failures.Count > 0) throw new InvalidDataException($"{Failure} {failures.Count} {string.Join(Environment.NewLine, failures)}");
        Require(groups.Count == Groups && count == Cases && bytes.AsSpan().SequenceEqual(fixture));
        vm.AssertManagedOnly();

        return bytes;
    }
}
