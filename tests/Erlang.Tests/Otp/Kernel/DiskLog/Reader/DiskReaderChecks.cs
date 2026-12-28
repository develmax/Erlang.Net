using static Erlang.Tests.DiskReaderNames;
using S = Erlang.Tests.DiskStorageContractNames;

namespace Erlang.Tests;

internal static class DiskReaderChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Selection, DefaultAndManagedRefusals);
        if (!OperatingSystem.IsWindows()) return;
        test(Managed, () => DiskReaderContract.Replay(Read(Fixture), null));
        test(Linked, () => DiskReaderContract.Replay(Read(Fixture), name => Read(Prefix + name + Extension)));
    }

    private static byte[] Read(string suffix)
    {
        var assembly = typeof(DiskReaderChecks).Assembly;
        var name = assembly.GetManifestResourceNames().Single(key => key.EndsWith(suffix, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);

        return bytes.ToArray();
    }

    private static void Reject(Action action)
    {
        try
        {
            action();
        }
        catch (ArgumentException)
        {
            return;
        }
        throw new InvalidDataException(Failure);
    }

    private static async Task DefaultAndManagedRefusals()
    {
        await using (var ordinary = new ProcessRuntime())
            DiskReaderContract.Require(!ordinary.Modules.Exports.Any(entry => entry.Module is Reader or Server or Log));
        await Refusals();
    }

    internal static async Task Refusals()
    {
        Reject(() => RuntimeModuleSelection.Managed(Log, LogDependencies));
        Reject(() => RuntimeModuleSelection.Managed(Server, ServerDependencies));
        foreach (var missing in ReaderDependencies)
            Reject(() => RuntimeModuleSelection.Managed(Reader, ReaderDependencies.Where(item => item != missing)));
        var choices = DiskReaderContract.SelectionFor(null).ToArray();
        foreach (var missing in new[] { Ets, Server, Log, S.Module })
            Reject(() => new RuntimeLibrarySelection(choices.Where(item => item.Module != missing)));
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = true };
        var omitted = new RuntimeLibrarySelection(choices.Where(item => item.Module is not (Reader or Server or Log)));
        await using (var standard = await ProcessRuntime.CreateWithOptionsAsync(omitted, options, default))
        {
            standard.AssertManagedOnly();
            DiskReaderContract.Require(!standard.Modules.Exports.Any(entry => entry.Module is Reader or Server or Log));
        }
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(choices), options, default);
        await OsContract.Exercise(
            vm,
            async caller =>
        {
            foreach (var module in new[] { Server, Log })
            {
                try
                {
                    _ = await vm.Modules.Call(
                        caller,
                        module,
                        Open,
                        Nil.Value
                    );
                }
                catch (ErlangException error) when (error.ExceptionClass == S.Error && error.Reason.Equals(Term.A(Undef)))
                {
                    continue;
                }
                throw new InvalidDataException(Failure);
            }
        }
        );
        vm.AssertManagedOnly();
    }
}
