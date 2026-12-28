using static Erlang.Tests.LocalFileContractNames;

namespace Erlang.Tests;

internal sealed partial class LocalFileContract
{
    internal static async Task DirectoryIsolation()
    {
        var host = Environment.CurrentDirectory;
        await DenyStartup(
            Selection(null),
            new RuntimeLibraryStartupOptions { StartDirectoryServer = true, AllowWorkingDirectoryChanges = true },
            NoServer
        );
        using var tree = new LocalFileContract();
        var work = tree.root.CreateSubdirectory(Work);
        var first = PrepareDirectory(work, FirstDirectory, FirstData);
        var second = PrepareDirectory(work, SecondDirectory, SecondData);

        await RunRuntime(
            null,
            false,
            async vm =>
        {
            var prim = vm.LibrarySelection.Modules.Single(entry => entry.Module == PrimFile);
            Require(prim.Exports.All(item => item.Name is not (SetCwd or GetCwd)));
            await OsContract.Exercise(
                vm,
                async caller =>
            {
                var result = await vm.Modules.Call(
                    caller,
                    FileApi,
                    SetCwd,
                    Term.String(first)
                );
                Require(result.Equals(Term.Tuple(Term.A(Error), Term.A(Unsupported))));
            }
            );
        }
        );
        Require(host == Environment.CurrentDirectory);

        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var peer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await Task.WhenAll(
            Concurrent(
                first,
                FirstData,
                second,
                SecondData,
                ready,
                peer.Task
            ),
            Concurrent(
                second,
                SecondData,
                first,
                FirstData,
                peer,
                ready.Task
            )
        );
        Require(host == Environment.CurrentDirectory);
        await DirectoryRename(first, second);
        Require(host == Environment.CurrentDirectory);

        Task Concurrent(
            string own,
            string data,
            string other,
            string foreign,
            TaskCompletionSource signal,
            Task wait
        ) => RunRuntime(
            null,
            false,
            async vm =>
            {
                var prim = vm.LibrarySelection.Modules.Single(entry => entry.Module == PrimFile);
                Require(prim.Exports.Any(entry => entry.Name == SetCwd && entry.Arity == 1));
                Require(prim.Exports.Count(entry => entry.Name == GetCwd && entry.Arity is 0 or 1) == 2);
                await OsContract.Exercise(
                    vm,
                    async caller =>
                {
                    try
                    {
                        Require(await vm.Modules.Call(
                            caller,
                            FileApi,
                            SetCwd,
                            Term.String(own)
                        ) is Atom { Name: Ok });
                    }
                    finally
                    {
                        signal.TrySetResult();
                    }
                    await wait.WaitAsync(caller.Cancellation);
                    Require(host == Environment.CurrentDirectory);
                    Require((await vm.Modules.Call(caller, FileApi, GetCwd)).Equals(StringResult(own)));
                }
                );
                // Another process in this VM sees the same directory. Its peer
                // runs in the same OS process with a different current directory.
                await OsContract.Exercise(vm, async caller =>
                {
                    await ReadOnlyDirectory(
                        caller,
                        own,
                        data,
                        other,
                        foreign
                    );
                    Require(host == Environment.CurrentDirectory);
                });
            },
            changeDirectory: true
        );
    }

    private static async Task ReadOnlyDirectory(
        ProcessContext caller,
        string own,
        string data,
        string other,
        string foreign
    )
    {
        ValueTask<Term> Api(string function, params Term[] args)
            => caller.Runtime.Modules.Call(
                caller,
                FileApi,
                function,
                args
            );
        var name = Term.String(FileApi);
        var absolute = Term.String(Path.Combine(other, FileApi));
        var raw = Term.List(Term.A(RawKind));
        var denied = Term.Tuple(Term.A(Error), Term.A(Denied));
        Require((await Api(GetCwd)).Equals(StringResult(own)));
        Require((await Api(ReadFile, name)).Equals(FileResult(data)));
        Require((await Api(ReadFile, absolute, raw)).Equals(FileResult(foreign)));
        Require((await Api(ReadFile, name, raw)).Equals(FileResult(data)));
        Require((await Api(ReadFile, absolute)).Equals(FileResult(foreign)));
        if (OperatingSystem.IsWindows())
            Require((await Api(ReadFile, Term.String(own[WindowsDriveLength..] + '/' + FileApi))).Equals(FileResult(data)));
        var target = Term.String(Path.Combine(own, RenameTarget));
        foreach (var source in new[] { name, absolute })
        {
            Require((await Api(WriteFile, source, Nil.Value)).Equals(denied));
            Require((await Api(
                WriteFile,
                source,
                Nil.Value,
                raw
            )).Equals(denied));
            Require((await Api(Open, source, Term.List(Term.A(Write)))).Equals(denied));
            Require((await Api(Open, source, Term.List(Term.A(Write), Term.A(RawKind)))).Equals(denied));
            Require((await Api(Rename, source, target)).Equals(denied));
            Require((await Api(Delete, source)).Equals(denied));
        }
        Require((await Api(MakeDirectory, target)).Equals(Term.Tuple(Term.A(Error), Term.A(Unsupported))));
        Require((await Api(ReadFile, name)).Equals(FileResult(data)));
        Require((await Api(ReadFile, absolute)).Equals(FileResult(foreign)));
    }

    private static Task DirectoryRename(string first, string second)
        => RunRuntime(
            null,
            true,
            vm => OsContract.Exercise(
                vm,
                async caller =>
            {
                ValueTask<Term> Api(string function, params Term[] args)
                    => vm.Modules.Call(
                        caller,
                        FileApi,
                        function,
                        args
                    );
                Require(await Api(SetCwd, Term.String(first)) is Atom { Name: Ok });
                Require((await Api(GetCwd)).Equals(StringResult(first)));
                var source = Term.String(FileApi);
                var target = Term.String(Path.Combine(second, RenameTarget));
                Require((await Api(ReadFile, source)).Equals(FileResult(FirstData)));
                Require(await Api(Rename, source, target) is Atom { Name: Ok });
                Require(!File.Exists(Path.Combine(first, FileApi)));
                Require((await Api(ReadFile, target)).Equals(FileResult(FirstData)));
                Require(await Api(Rename, target, source) is Atom { Name: Ok });
                Require(File.ReadAllText(Path.Combine(first, FileApi)) == FirstData);
                Require(File.ReadAllText(Path.Combine(second, FileApi)) == SecondData);
                Require(!File.Exists(Path.Combine(second, RenameTarget)));
            }
            ),
            changeDirectory: true
        );
}
