using System.Security.Cryptography;
using static Erlang.Tests.DiskStorageContractNames;

namespace Erlang.Tests;

internal static class DiskStorageChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Selection, Refusals);
        if (!OperatingSystem.IsWindows()) return;
        test(Managed, () => DiskStorageContract.Replay(Read(Source, Digest), null));
        test(Linked, () => DiskStorageContract.Replay(Read(Source, Digest), Read(Image, ImageDigest)));
    }

    private static byte[] Read(string suffix, string hash)
    {
        var assembly = typeof(DiskStorageChecks).Assembly;
        var name = assembly.GetManifestResourceNames().Single(key => key.EndsWith(suffix, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        var bytes = copy.ToArray();
        DiskStorageContract.Require(Convert.ToHexString(SHA256.HashData(bytes)) == hash);

        return bytes;
    }

    internal static async Task Refusals()
    {
        foreach (var omitted in Dependencies)
        {
            try
            {
                _ = RuntimeModuleSelection.Managed(Module, Dependencies.Where(name => name != omitted));
            }
            catch (ArgumentException)
            {
                continue;
            }
            throw new InvalidDataException(Failure);
        }
        try
        {
            _ = new RuntimeLibrarySelection(DiskStorageContract.SelectionFor(null)
                .Select(entry => entry.Module == Io ? RuntimeModuleSelection.ManagedFileIoRequests() : entry));
        }
        catch (ArgumentException)
        {
            if (OperatingSystem.IsWindows()) await CheckReadOnly();

            return;
        }
        throw new InvalidDataException(Failure);
    }

    private static async Task CheckReadOnly()
    {
        var root = Directory.CreateTempSubdirectory(Root);
        try
        {
            var options = new RuntimeLibraryStartupOptions { ManagedOnly = true, StartLocalFileServer = true };
            await using var vm = await ProcessRuntime.CreateWithOptionsAsync(
                new RuntimeLibrarySelection(DiskStorageContract.SelectionFor(null)), options, default);
            var name = Term.String(Path.Combine(root.FullName, DeniedFile));
            await OsContract.Exercise(
                vm,
                async caller =>
            {
                try
                {
                    _ = await vm.Modules.Call(
                        caller,
                        Module,
                        ExtOpen,
                        name,
                        Term.A(Truncate),
                        Term.A(ReadWrite),
                        Term.A(None)
                    );
                }
                catch (ErlangException failure) when (failure.ExceptionClass == ErlangExceptionClasses.Throw)
                {
                    DiskStorageContract.Require(failure.Reason.Equals(
                        Term.Tuple(Term.A(Error), Term.Tuple(Term.A(FileError), name, Term.A(Denied)))));

                    return;
                }
                throw new InvalidDataException(Failure);
            }
            );
            DiskStorageContract.Require(!root.EnumerateFileSystemInfos().Any());
            await TruncatedEntry(vm, root);
            vm.AssertManagedOnly();
        }
        finally
        {
            root.Delete(true);
        }
    }

    // This deliberately exceeds the CLR binary representation. The live OTP
    // packet uses a smaller torn entry rather than asking ERTS to allocate 4 GiB.
    private static async Task TruncatedEntry(ProcessRuntime vm, DirectoryInfo root)
    {
        var path = Path.Combine(root.FullName, TornFile);
        byte[] header = [1, 2, 3, 4, 99, 88, 77, 11];
        byte[] torn = [255, 255, 255, 255, 12, 33, 44, 55, 7];
        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
        {
            stream.Write(header);
            stream.Write(torn);
        }
        await OsContract.Exercise(
            vm,
            async caller =>
        {
            var name = Term.String(path);
            var mode = Term.A(ReadOnly);
            var opened = await vm.Modules.Call(
                caller,
                Module,
                IntOpen,
                name,
                Term.A(False),
                mode,
                Term.A(None)
            );
            if (opened is not TupleTerm { Items: [Atom { Name: Ok }, TupleTerm { Items: [_, var cache, _, _] }] })
                throw new InvalidDataException(Failure);
            try
            {
                var actual = await vm.Modules.Call(
                    caller,
                    Module,
                    ReadChunk,
                    cache,
                    name,
                    Term.I(0),
                    Nil.Value,
                    Term.I(1)
                );
                var continuation = Term.Tuple(
                    Term.A(Continuation),
                    caller.Self,
                    Term.I(torn.Length),
                    Nil.Value
                );
                DiskStorageContract.Require(actual.Equals(Term.Tuple(cache, Term.Tuple(continuation, Nil.Value, Term.I(1)))));
            }
            finally
            {
                DiskStorageContract.Require(await vm.Modules.Call(
                    caller,
                    Module,
                    Close,
                    cache,
                    name,
                    mode
                ) is Atom { Name: Ok });
            }
        }
        );
        DiskStorageContract.Require(System.IO.File.ReadAllBytes(path).SequenceEqual(header.Concat(torn)));
    }
}
