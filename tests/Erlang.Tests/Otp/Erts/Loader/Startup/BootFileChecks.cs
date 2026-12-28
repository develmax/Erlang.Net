using static Erlang.Tests.BootFileNames;

namespace Erlang.Tests;

internal static class BootFileChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        if (!OperatingSystem.IsWindows()) return;
        test(Selection, () => Refusals(BootFileSet.Read));
        test(Admission, () => ChangedOrigins(BootFileSet.Read));
        test(Race, () => ConcurrentFetch(BootFileSet.Read));
        test(ServerCase, () => ServerLifecycle(BootFileSet.Read));
        test(CodeCase, () => DynamicLoading(BootFileSet.Read));
        test(PairedCase, () => Paired(BootFileSet.Read, BootFileSet.Read(Contract)));
    }

    private static RuntimeModuleSelection DictionaryImage(byte[] bytes)
        => RuntimeModuleSelection.BeamWithRegistryImports(Dictionary, bytes, [Runtime, Lists]);

    private static RuntimeLibrarySelection Profile(RuntimeModuleSelection init, RuntimeModuleSelection dictionary)
        => new([
            RuntimeModuleSelection.Managed(Runtime),
            RuntimeModuleSelection.Managed(Lists),
            init,
            dictionary
        ]);

    private static void Refuse(Action check)
    {
        try
        {
            check();
        }
        catch (ArgumentException)
        {
            return;
        }
        throw new InvalidDataException(Failure);
    }

    internal static async Task Refusals(Func<string, byte[]> image)
    {
        using var root = new BootFileSet();
        var raw = image(Dictionary);
        var path = root.Put(Dictionary, raw);
        var dictionary = DictionaryImage(raw);
        var named = dictionary.WithBootFile(path);
        Refuse(() => dictionary.WithBootFile(Path.GetFileName(path)));
        Refuse(() => dictionary.WithBootFile(Path.Combine(root.DirectoryPath, BadName)));
        Refuse(() => named.WithBootFile(path));
        Refuse(() => RuntimeModuleSelection.Managed(Runtime).WithBootFile(path));
        Refuse(() => DictionaryImage(image(Code)).WithBootFile(path));
        var changed = raw.ToArray();
        changed[^1] ^= 1;
        Refuse(() => DictionaryImage(changed).WithBootFile(path));
        Refuse(() => Profile(RuntimeModuleSelection.ManagedLoaderInit(), named));
        var old = Profile(RuntimeModuleSelection.ManagedLoaderInit(), dictionary);
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(old, new RuntimeLibraryStartupOptions(), default);
        var selected = vm.LibrarySelection.Modules.Single(module => module.Module == Init);
        BootFileSet.Require(!selected.Exports.Any(fn => fn.Name is Fetch or Choice));
        root.Verify();
    }

    private static async Task RejectStartup(
        RuntimeLibrarySelection libraries,
        Func<Exception, bool> expected,
        bool managedOnly = false
    )
    {
        try
        {
            var options = new RuntimeLibraryStartupOptions { ManagedOnly = managedOnly };
            await using var unexpected = await ProcessRuntime.CreateWithOptionsAsync(libraries, options, default);
        }
        catch (Exception error) when (expected(error))
        {
            return;
        }

        throw new InvalidDataException(Failure);
    }

    internal static async Task ChangedOrigins(Func<string, byte[]> image)
    {
        using var root = new BootFileSet();
        var raw = image(Dictionary);
        var path = root.Put(Dictionary, raw);
        var init = RuntimeModuleSelection.ManagedCodeLoaderInit();
        var profile = Profile(init, DictionaryImage(raw).WithBootFile(path));
        root.Remove(path);
        await RejectStartup(profile, error => error is ManagedOnlyViolationException { Module: Dictionary }, true);
        await RejectStartup(profile, error => error is ArgumentException);
        var changed = raw.ToArray();
        changed[^1] ^= 1;
        BootFileSet.Require(root.Put(Dictionary, changed) == path);
        await RejectStartup(profile, error => error is ArgumentException);

        // An identical file hash cannot prove the name inside the admitted image.
        var wrong = RuntimeModuleSelection.BeamWithRegistryImports(Pending, raw, [Runtime, Lists]);
        var mismatch = Profile(init, root.Include(wrong, raw));
        await RejectStartup(mismatch, error => error is InvalidOperationException { InnerException: InvalidDataException });

        root.Remove(path);
        BootFileSet.Require(root.Put(Dictionary, raw) == path);
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(profile, new RuntimeLibraryStartupOptions(), default);
        await OsContract.Exercise(
            vm,
            async caller =>
        {
            var expected = Term.List(Term.Tuple(Term.A(Dictionary), Term.String(path)));
            BootFileSet.Require((await vm.Modules.Call(caller, Init, Fetch)).Equals(expected));
            BootFileSet.Require(await vm.Modules.Call(caller, Init, Fetch) is Nil);
        }
        );
        root.Verify();
    }

    internal static async Task ConcurrentFetch(Func<string, byte[]> image)
    {
        using var first = new BootFileSet();
        using var second = new BootFileSet();
        var bytes = image(Dictionary);

        async Task Read(BootFileSet folder)
        {
            var path = folder.Put(Dictionary, bytes);
            var profile = Profile(RuntimeModuleSelection.ManagedCodeLoaderInit(), DictionaryImage(bytes).WithBootFile(path));
            await using var vm = await ProcessRuntime.CreateWithOptionsAsync(profile, new RuntimeLibraryStartupOptions(), default);
            var responses = new Term[8];
            var readers = Enumerable.Range(0, responses.Length).Select(index => vm.Spawn(async caller =>
            {
                _ = await caller.ReceiveAsync(term => term is Atom { Name: Start } ? term : null);
                responses[index] = await vm.Modules.Call(caller, Init, Fetch);

                return Nil.Value;
            })).ToArray();
            foreach (var reader in readers) vm.Send(reader.Pid, Term.A(Start));
            var results = await Task.WhenAll(readers.Select(reader => reader.Completion))
                .WaitAsync(TimeSpan.FromSeconds(Deadline));
            BootFileSet.Require(results.All(result => result is Atom { Name: Normal }));
            var expected = Term.List(Term.Tuple(Term.A(Dictionary), Term.String(path)));
            BootFileSet.Require(responses.Count(item => item.Equals(expected)) == 1);
            BootFileSet.Require(responses.Count(item => item is Nil) == responses.Length - 1);
            await OsContract.Exercise(
                vm,
                async caller =>
            {
                BootFileSet.Require(await vm.Modules.Call(caller, Init, Fetch) is Nil);
                BootFileSet.Require(await vm.Modules.Call(caller, Init, Choice) is Atom { Name: Strict });
            }
            );
            folder.Verify();
        }

        await Task.WhenAll(Read(first), Read(second));
    }

    private static async Task Exercise(
        Func<string, byte[]> image,
        bool dictionary,
        Func<ProcessRuntime, BootFileSet, ProcessContext, Task> body,
        bool paired = false
    )
    {
        using var root = new BootFileSet();
        if (dictionary) root.Put(Dictionary, image(Dictionary));
        if (paired) root.Put(Pending, image(Pending));
        var selection = new RuntimeLibrarySelection(BootFileServer.Selection(root, image, false));
        var options = new RuntimeLibraryStartupOptions { StartLocalFileServer = true };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(selection, options, default);
        foreach (var name in new[] { Code, Server })
        {
            var receipt = vm.LibrarySelection.Modules.Single(item => item.Module == name);
            BootFileSet.Require(receipt.Backend == RuntimeModuleBackend.Beam && receipt.InputSha256 == Images[name]);
        }
        BootFileSet.Require(vm.LibrarySelection.Modules.Where(item => item.Module != Code && item.Module != Server)
            .All(item => item.Backend == RuntimeModuleBackend.Managed && item.InputSha256 == null && item.RegistryImports.Count == 0));
        await BootFileServer.WithOwner(vm, root, () => OsContract.Exercise(vm, caller => body(vm, root, caller)));
        root.Verify();
    }

    private static async Task CheckPath(ProcessContext caller, BootFileSet root, string module)
    {
        var name = Term.A(module);
        var expected = BootFileServer.Normalize(Path.Combine(root.DirectoryPath, module + Extension));
        var actual = await caller.Runtime.Modules.Call(
            caller,
            Code,
            Which,
            name
        );
        BootFileSet.Require(actual.Equals(expected));
        var loaded = await caller.Runtime.Modules.Call(
            caller,
            Code,
            Loaded,
            name
        );
        BootFileSet.Require(loaded.Equals(Term.Tuple(Term.A(FileApi), expected)));
    }

    internal static Task ServerLifecycle(Func<string, byte[]> image)
        => Exercise(
            image,
            false,
            async (vm, root, caller) =>
        {
            BootFileSet.Require(vm.WhereIs(Server) is Pid && vm.WhereIs(Loader) is Pid);
            BootFileSet.Require(await vm.Modules.Call(caller, Init, Fetch) is Nil);
            BootFileSet.Require(await vm.Modules.Call(caller, Init, Choice) is Atom { Name: Strict });
            await CheckPath(caller, root, Server);
            await CheckPath(caller, root, Code);
            Term known = Term.List(Term.A(Server), Term.A(Code), Term.A(Runtime));
            BootFileSet.Require(await vm.Modules.Call(
                caller,
                Code,
                Ensure,
                known
            ) is Atom { Name: Ok });
            BootFileSet.Require(await vm.Modules.Call(
                caller,
                Code,
                Ensure,
                Nil.Value
            ) is Atom { Name: Ok });
        }
        );

    internal static Task DynamicLoading(Func<string, byte[]> image)
        => Exercise(
            image,
            true,
            async (vm, root, caller) =>
        {
            var module = Term.A(Dictionary);
            BootFileSet.Require(!vm.Modules.IsModuleLoaded(Dictionary));
            BootFileSet.Require(await vm.Modules.Call(
                caller,
                Code,
                Loaded,
                module
            ) is Atom { Name: False });
            var missing = Term.A(Missing);
            Term expected = Term.Tuple(Term.A(Error), Term.List(Term.Tuple(missing, Term.A(NoFile))));
            Term actual = await vm.Modules.Call(
                caller,
                Code,
                Ensure,
                Term.List(missing, missing)
            );
            BootFileSet.Require(actual.Equals(expected) && !vm.Modules.IsModuleLoaded(Missing));
            var loaded = await vm.Modules.Call(
                caller,
                Code,
                Ensure,
                Term.List(module, module)
            );
            BootFileSet.Require(loaded is Atom { Name: Ok } && vm.Modules.IsModuleLoaded(Dictionary));
            await CheckPath(caller, root, Dictionary);
            BootFileSet.Require(await vm.Modules.Call(caller, Dictionary, New) is Nil);
            BootFileSet.Require(await vm.Modules.Call(
                caller,
                Code,
                Ensure,
                Term.List(module)
            ) is Atom { Name: Ok });
        }
        );

    internal static async Task<byte[]> Paired(Func<string, byte[]> image, byte[] fixture)
    {
        BootFileSet.Require(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(fixture)) == Digest);
        byte[]? encoded = null;
        await Exercise(
            image,
            false,
            async (vm, root, caller) =>
        {
            await CheckPath(caller, root, Server);
            var initial = await vm.Modules.Call(caller, Init, Fetch);
            var choice = await vm.Modules.Call(caller, Init, Choice);
            Term known = Term.List(Term.A(Server), Term.A(Code), Term.A(Runtime));
            var active = await vm.Modules.Call(
                caller,
                Code,
                Ensure,
                known
            );
            Term module = Term.A(Pending);
            var before = await vm.Modules.Call(
                caller,
                Code,
                Loaded,
                module
            );
            BootFileSet.Require(!vm.Modules.IsModuleLoaded(Pending));
            var missing = Term.A(Missing);
            var absent = await vm.Modules.Call(
                caller,
                Code,
                Ensure,
                Term.List(missing, missing)
            );
            var ready = await vm.Modules.Call(
                caller,
                Code,
                Ensure,
                Term.List(module, module)
            );
            BootFileSet.Require(vm.Modules.IsModuleLoaded(Pending));
            await CheckPath(caller, root, Pending);
            var again = await vm.Modules.Call(
                caller,
                Code,
                Ensure,
                Term.List(module)
            );
            var fresh = await vm.Modules.Call(caller, Pending, New);
            encoded = ExternalTermFormat.Encode(Term.Tuple(
                initial,
                choice,
                active,
                before,
                absent,
                ready,
                fresh,
                again
            ));
        },
            true
        );
        BootFileSet.Require(encoded!.AsSpan().SequenceEqual(fixture));

        return encoded!;
    }
}
