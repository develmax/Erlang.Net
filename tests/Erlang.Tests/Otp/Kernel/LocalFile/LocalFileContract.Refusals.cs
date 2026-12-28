using static Erlang.Tests.LocalFileContractNames;

namespace Erlang.Tests;

internal sealed partial class LocalFileContract
{
    private const string ReadFile = "read_file";
    private const string WriteFile = "write_file";
    private const string Delete = "delete";
    private const string Rename = "rename";
    private const string Denied = "eacces";
    private const string Unsupported = "enotsup";
    private const string Error = "error";
    private const string Write = "write";
    private const string Exclusive = "exclusive";
    private const string Append = "append";
    private const string Compressed = "compressed";
    private const string Delayed = "delayed_write";
    private const string DirectoryMode = "directory";
    private const string MonitorNodes = "monitor_nodes";
    private const string NetworkFlag = "dflag_unicode_io";
    private const string FileRequest = "request";
    private const string LayerDiagnostic = "Select an implementation of the requested compressed or delayed-write layer";
    private const string MissingSupportDiagnostic = "Local files require";
    private const string MissingStartupDiagnostic = "AllowLocalFileWrites requires";
    private const string DeviceDiagnostic = "The local io:request/2 selection requires";
    private const string MakeDirectory = "make_dir";
    private const string Other = "other";
    private const string Missing = "missing";

    internal static async Task Refusals()
    {
        foreach (var item in new[] { (Raw, new[] { Runtime, PrimFile, ListLayer }),
            (ListLayer, [Runtime, Raw]), (Server, [Runtime, Raw, Unicode]), (PrimBuffer, [Runtime]) })
            foreach (var omitted in item.Item2)
                ExpectArgument(() => RuntimeModuleSelection.Managed(item.Item1, item.Item2.Where(name => name != omitted)));
        ExpectArgument(() => RuntimeModuleSelection.Managed(Io, [Runtime, Unicode, Network]));
        ExpectArgument(() => new RuntimeLibrarySelection(Selection(null).Where(entry => entry.Module != Network)));
        await DenyStartup(Selection(null), new RuntimeLibraryStartupOptions { AllowLocalFileWrites = true }, MissingStartupDiagnostic);
        await DenyStartup(OsContract.Selection(null), new RuntimeLibraryStartupOptions { StartLocalFileServer = true }, MissingSupportDiagnostic);
        foreach (string dependency in new[] { PrimBuffer, FileApi })
        {
            var incomplete = Selection(null).Select(item => item.Module != PrimFile ? item
                : RuntimeModuleSelection.Managed(PrimFile, item.Dependencies.Where(name => name != dependency)));
            await DenyStartup(incomplete, new RuntimeLibraryStartupOptions { StartLocalFileServer = true }, MissingSupportDiagnostic);
        }
        var directoryOnly = new RuntimeLibraryStartupOptions { ManagedOnly = true, StartDirectoryServer = true };
        using var tree = new LocalFileContract();
        var path = Path.Combine(tree.root.FullName, Owner);
        var name = Term.String(path);
        var text = new BitString("abc"u8.ToArray());
        File.WriteAllBytes(path, text.ToArray());
        await using (var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(OsContract.Selection(null)), directoryOnly, default))
        {
            await OsContract.Exercise(
                vm,
                async caller =>
            {
                var refusal = Term.Tuple(Term.A(Error), Term.A(Unsupported));
                Require((await vm.Modules.Call(
                    caller,
                    FileApi,
                    ReadFile,
                    name
                )).Equals(refusal));
                Require((await vm.Modules.Call(
                    caller,
                    FileApi,
                    WriteFile,
                    name,
                    text
                )).Equals(refusal));
                Require(vm.LibrarySelection.Modules.Single(item => item.Module == PrimFile).Exports.All(entry => entry.Name != ReadFile));
            }
            );
        }
        await Run(
            null,
            false,
            async caller =>
        {
            var vm = caller.Runtime;
            var denied = Term.Tuple(Term.A(Error), Term.A(Denied));
            var unsupported = Term.Tuple(Term.A(Error), Term.A(Unsupported));
            var other = Term.String(Path.Combine(tree.root.FullName, Other));
            var raw = Term.List(Term.A(RawKind));

            ValueTask<Term> Call(string op, params Term[] args) => vm.Modules.Call(
                caller,
                FileApi,
                op,
                args
            );
            Require((await Call(ReadFile, name)).Equals(Term.Tuple(Term.A(Ok), text)));
            Require((await Call(ReadFile, name, raw)).Equals(Term.Tuple(Term.A(Ok), text)));
            Require((await Call(MakeDirectory, other)).Equals(unsupported));
            Require((await Call(WriteFile, name, Nil.Value)).Equals(denied));
            Require((await Call(
                WriteFile,
                name,
                Nil.Value,
                raw
            )).Equals(denied));
            Require((await Call(Delete, name)).Equals(denied));
            Require((await Call(Delete, name, raw)).Equals(denied));
            Require((await Call(Rename, name, other)).Equals(denied));
            foreach (var mode in new[] { Write, Append, Exclusive })
            {
                Require((await Call(Open, other, Term.List(Term.A(mode)))).Equals(denied));
                Require((await Call(Open, other, Term.List(Term.A(mode), Term.A(RawKind)))).Equals(denied));
            }
            foreach (var mode in new[] { Compressed, Delayed })
                await Reject(() => Call(Open, name, Term.List(Term.A(RawKind), Term.A(mode))), LayerDiagnostic);
            await Reject(() => vm.Modules.Call(
                caller,
                Io,
                FileRequest,
                caller.Self,
                Term.A(Missing)
            ), DeviceDiagnostic);
            var protocol = vm.LibrarySelection.Modules.Single(item => item.Module == Io);
            Require(protocol.Exports.Count == 1 && protocol.Exports.Single().Name == FileRequest && protocol.Exports.Single().Arity == 2);
            var flags = vm.LibrarySelection.Modules.Single(item => item.Module == Network);
            Require(flags.Exports.Count == 2);
            Require(flags.Exports.Any(entry => entry.Name == NetworkFlag && entry.Arity == 1));
            Require(flags.Exports.Any(entry => entry.Name == MonitorNodes && entry.Arity == 1));

            ValueTask<Term> NetworkCall(string op, Term argument) => vm.Modules.Call(
                caller,
                Network,
                op,
                argument
            );
            Require((await NetworkCall(NetworkFlag, caller.Self)).Equals(Term.A(True)));
            Require((await NetworkCall(MonitorNodes, Term.A(True))).Equals(Term.A(Ok)));
            Require((await NetworkCall(MonitorNodes, Term.A(Missing))).Equals(Term.A(Error)));
            Require((await NetworkCall(MonitorNodes, Term.A(False))).Equals(Term.A(Ok)));
            Require(!File.Exists(Term.Text(other)) && !Directory.Exists(Term.Text(other)));
        }
        );
        Require(File.ReadAllBytes(path).AsSpan().SequenceEqual(text.ToArray()));
    }

    private static void ExpectArgument(Action create)
    {
        try
        {
            create();
        }
        catch (ArgumentException)
        {
            return;
        }
        throw new InvalidDataException(Failure);
    }

    private static async Task DenyStartup(IEnumerable<RuntimeModuleSelection> selection, RuntimeLibraryStartupOptions options, string diagnostic)
    {
        try
        {
            await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(selection), options, default);
        }
        catch (InvalidOperationException error) when (error.Message.StartsWith(diagnostic, StringComparison.Ordinal))
        {
            return;
        }
        throw new InvalidDataException(Failure);
    }

    private static async Task Reject(Func<ValueTask<Term>> call, string diagnostic)
    {
        try
        {
            _ = await call();
        }
        catch (NotSupportedException error) when (error.Message.StartsWith(diagnostic, StringComparison.Ordinal))
        {
            return;
        }
        throw new InvalidDataException(Failure);
    }
}
