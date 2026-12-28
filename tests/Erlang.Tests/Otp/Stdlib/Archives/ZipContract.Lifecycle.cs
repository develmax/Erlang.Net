using System.Security.Cryptography;
using static Erlang.Tests.ZipContractNames;
using L = Erlang.Tests.ZipLifecycleNames;

namespace Erlang.Tests;

internal sealed partial class ZipContract
{
    internal static async Task<byte[]> Lifecycle(
        byte[] source,
        byte[] fixture,
        byte[] events,
        Func<string, byte[]>? image,
        bool? disk = null,
        Action<byte[]>? report = null
    )
    {
        Require(Convert.ToHexString(SHA256.HashData(source)) == Digest);
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == L.Digest);
        Require(Convert.ToHexString(SHA256.HashData(events)) == L.EventDigest);
        var archive = (TupleTerm)ExternalTermFormat.Decode(source);
        var groups = Cons.Items(ExternalTermFormat.Decode(fixture)).Cast<TupleTerm>().ToArray();
        Require(groups.Length == L.Groups && groups.Sum(group => Cons.Items(group.Items[1]).Count()) == L.Count);
        var options = new RuntimeLibraryStartupOptions
        {
            ManagedOnly = image == null,
            StartLocalFileServer = true,
            AllowLocalFileWrites = true,
            StartDirectoryServer = true,
            AllowDirectoryCreation = true
        };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(Selection(image)), options, default);
        if (image == null)
        {
            vm.AssertManagedOnly();
            Require(vm.LibrarySelection.Modules.All(item => item.Backend == RuntimeModuleBackend.Managed
                && item.RegistryImports.Count == 0 && item.InputSha256 == null));
        }
        else
        {
            foreach (var (name, digest) in Images)
                Require(vm.LibrarySelection.Modules.Single(item => item.Module == name) is
                { Backend: RuntimeModuleBackend.Beam, InputSha256: var hash } && hash == digest);
        }
        var results = new List<Term>();
        var expected = new List<Term>();
        var failures = new List<string>();
        int observations = 0;
        foreach (var group in groups)
        {
            var label = ((Atom)group.Items[0]).Name;
            bool file = label is L.Files or L.Supplementary;
            if (disk != null && disk.Value != file) continue;
            if (!OperatingSystem.IsWindows() && label == L.Supplementary) continue;
            var rows = new List<Term>();
            await OsContract.Exercise(
                vm,
                async caller =>
            {
                var contract = new ZipContract(caller, (BitString)archive.Items[1], archive.Items[2]);
                var handler = label == L.Paths ? await LocalLoggerTranscript.Start(caller) : null;
                foreach (TupleTerm row in Cons.Items(group.Items[1]))
                {
                    var key = row.Items[0];
                    var result = await contract.Observe(() => contract.LifecycleCase(label, key));
                    ++observations;
                    if (!result.Equals(row.Items[1]))
                        failures.Add($"{label} {rows.Count + 1} expected {row.Items[1]}, got {result}");
                    rows.Add(Term.Tuple(key, result));
                }
                if (handler != null)
                {
                    var messages = handler.Take();
                    var captured = ExternalTermFormat.Encode(messages);
                    Require(Cons.Items(messages).Count() == L.EventCount && captured.AsSpan().SequenceEqual(events));
                    report?.Invoke(captured);
                }
            }
            );
            expected.Add(group);
            results.Add(Term.Tuple(group.Items[0], Cons.From(rows)));
        }
        if (failures.Count != 0)
            throw new InvalidDataException($"{L.Failure} {failures.Count}/{observations}{System.Environment.NewLine}"
                + string.Join(System.Environment.NewLine, failures));
        var actual = ExternalTermFormat.Encode(Cons.From(results));
        if (disk == null)
            Require(observations == L.Count - (OperatingSystem.IsWindows() ? 0 : L.Windows));
        var bytes = disk == null && OperatingSystem.IsWindows() ? fixture : ExternalTermFormat.Encode(Cons.From(expected));
        Require(observations > 0 && actual.AsSpan().SequenceEqual(bytes));
        if (image == null) vm.AssertManagedOnly();

        return actual;
    }

    private async ValueTask<Term> LifecycleCase(string group, Term key)
    {
        switch (group)
        {
            case L.Writer:
                var args = ((TupleTerm)key).Items;

                return await Call(
                    ((Atom)args[0]).Name,
                    args[1],
                    Nil.Value,
                    InMemory
                );
            case L.Extras:
                var archive = ((TupleTerm)key).Items[1];
                var uid = Term.Tuple(Term.A(Extra), Term.List(Term.A(L.Uid)));
                var extended = Term.Tuple(Term.A(Extra), Term.List(Term.A(L.Uid), Term.A(L.Extended)));

                return Term.Tuple(
                    await Observe(() => Call(ListDir, archive, Term.List(uid))),
                    await Observe(() => Call(ListDir, archive, Term.List(extended))),
                    await Observe(() => Call(Unzip, archive, Term.List(Term.A(Memory), extended)))
                );
            case L.Paths:
                var entry = ((TupleTerm)((Cons)files).Head).Items;
                var image = await ImageBytes(L.PathArchive, Term.List(Term.Tuple(key, entry[1], entry[2])));
                var names = Term.Tuple(Term.A(FileList), Term.List(key));

                return Term.Tuple(
                    await Call(ListDir, image, Term.List(Term.A(L.NameOnly))),
                    await Observe(() => Call(Unzip, image, InMemory)),
                    await Observe(() => Call(Unzip, image, Term.List(Term.A(Memory), names)))
                );
            case L.Lifetime:
                return await Lifetime(key);
            case L.Files or L.Supplementary:
                return await FilesOnDisk(((Atom)key).Name, group == L.Supplementary);
            default:
                throw new InvalidDataException(L.Failure);
        }
    }

    private async ValueTask<Term> ImageBytes(string name, Term contents)
    {
        var options = Term.List(Term.A(Memory), Term.Tuple(Term.A(Extra), Nil.Value));
        var result = Unwrap(await Call(
            Create,
            Term.String(name),
            contents,
            options
        ));

        return ((TupleTerm)result).Items[1];
    }

    private async ValueTask<Term> DownReason(ReferenceTerm reference)
        => (await context.ReceiveAsync(message =>
            message is TupleTerm { Items: [Atom { Name: Down }, var tag, _, _, var reason] } && tag.Equals(reference)
                ? reason : null))!;

    private async ValueTask<Term> Lifetime(Term key)
    {
        var vm = context.Runtime;
        if (key is Atom { Name: L.MissingChecksum })
        {
            var previous = await Bif(L.Flag, Term.A(L.Trap), Term.A(True));
            try
            {
                var handle = (Pid)Unwrap(await Call(Open, sample, InMemory));
                var reference = vm.Monitor(context, handle);
                vm.Send(handle, Term.Tuple(context.Self, Term.Tuple(Term.A(L.Checksum), Term.String(Missing))));
                var reason = await DownReason(reference);
                var linked = await context.ReceiveAsync(message => message is TupleTerm { Items: [Atom { Name: ExitTag }, var from, var exit] }
                    && from.Equals(handle) ? exit : null);
                Require(reason.Equals(linked));

                return reason;
            }
            finally
            {
                _ = await Bif(L.Flag, Term.A(L.Trap), previous);
            }
        }
        var caller = context.Self;
        var payload = sample.ToArray();
        var (owner, monitor) = vm.SpawnMonitor(
            context,
            async worker =>
        {
            var handle = Unwrap(await vm.Modules.Call(
                worker,
                Module,
                Open,
                new BitString(payload),
                InMemory
            ));
            vm.Send(caller, Term.Tuple(worker.Self, handle));
            var why = await worker.ReceiveAsync(message => message);
            throw new ErlangException(why!, ErlangExceptionClasses.Exit);
        }
        );
        var server = (await context.ReceiveAsync(message =>
            message is TupleTerm { Items: [var from, Pid handle] } && from.Equals(owner.Pid) ? handle : null))!;
        var check = vm.Monitor(context, server);
        vm.Send(owner.Pid, key);
        Require((await DownReason(monitor)).Equals(key));

        return await DownReason(check);
    }
}
