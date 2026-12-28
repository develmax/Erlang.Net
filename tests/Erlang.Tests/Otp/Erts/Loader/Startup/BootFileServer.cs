using static Erlang.Tests.BootFileNames;

namespace Erlang.Tests;

internal static class BootFileServer
{
    internal static IEnumerable<RuntimeModuleSelection> Selection(
        BootFileSet origins, Func<string, byte[]> image, bool linkedIo)
    {
        foreach (var item in LocalFileContract.Selection(null))
        {
            if (item.Module == Init) yield return RuntimeModuleSelection.ManagedCodeLoaderInit();
            else if (item.Module != Io) yield return item;
            else if (!linkedIo) yield return RuntimeModuleSelection.ManagedArchiveIoRequests();
        }
        yield return RuntimeModuleSelection.Managed(Ets);
        yield return RuntimeModuleSelection.Managed(Maps);
        yield return RuntimeModuleSelection.Managed(Zlib, [Runtime]);
        yield return RuntimeModuleSelection.Managed(PrimZip, [Runtime, PrimFile, Zlib]);
        yield return RuntimeModuleSelection.ManagedLocalArchiveLoader();
        foreach (var name in new[] { Server, Code })
        {
            var bytes = image(name);
            BootFileSet.Require(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)) == Images[name]);
            string[] dependencies = name == Server
                ? [Loader, Runtime, Ets, Filename, Init, Lists, Maps, Os, Persistent]
                : [Server, Loader, Runtime, FileApi, Filename, Init, Io, Lists, Maps, Unicode, Zlib];
            if (linkedIo && name == Code) dependencies = [.. dependencies, Library, BootFileNames.Features];
            yield return origins.Include(RuntimeModuleSelection.BeamWithRegistryImports(name, bytes, dependencies), bytes);
        }
    }

    internal static Term Normalize(string path)
        => Term.String(char.ToLowerInvariant(path[0]) + path[1..].Replace('\\', '/'));

    internal static async Task WithOwner(ProcessRuntime vm, BootFileSet origins, Func<Task> work)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var owner = vm.Spawn(async caller =>
        {
            try
            {
                caller.TrapExits = true;
                var loader = await vm.Modules.Call(caller, Loader, Start);
                BootFileSet.Require(loader is TupleTerm { Items: [Atom { Name: Ok }, Pid] });
                var path = Normalize(origins.DirectoryPath);
                var changed = await vm.Modules.Call(
                    caller,
                    Loader,
                    SetPath,
                    Term.List(path)
                );
                BootFileSet.Require(changed.Equals(Term.A(Ok)));
                var result = await vm.Modules.Call(
                    caller,
                    Server,
                    StartLink,
                    Term.List(path, Term.A(Embedded))
                );
                BootFileSet.Require(result is TupleTerm { Items: [Atom { Name: Ok }, Pid] });
                started.TrySetResult();
                _ = await caller.ReceiveAsync(term => term is Atom { Name: Stop } ? term : null);
            }
            catch (Exception error)
            {
                started.TrySetException(error);
                throw;
            }

            return Nil.Value;
        });
        try
        {
            try
            {
                await started.Task.WaitAsync(TimeSpan.FromSeconds(Deadline));
            }
            catch (TimeoutException error)
            {
                Term? state = null;
                await OsContract.Exercise(
                    vm,
                    async caller =>
                {
                    state = await vm.Modules.Call(
                        caller,
                        Runtime,
                        Inspect,
                        owner.Pid,
                        Term.List(Term.A(Messages), Term.A(Stack))
                    );
                }
                );
                throw new TimeoutException($"{Failure} {state}", error);
            }
            await work();
        }
        finally
        {
            vm.Send(owner.Pid, Term.A(Stop));
            if (started.Task.IsCompletedSuccessfully)
            {
                var reason = await owner.Completion.WaitAsync(TimeSpan.FromSeconds(Deadline));
                BootFileSet.Require(reason is Atom { Name: Normal });
            }
        }
    }
}
