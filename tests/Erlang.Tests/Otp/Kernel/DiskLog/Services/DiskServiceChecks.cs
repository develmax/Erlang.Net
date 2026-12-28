using static Erlang.Term;
using static Erlang.Tests.DiskServiceNames;
using R = Erlang.Tests.DiskReaderNames;
using S = Erlang.Tests.DiskStorageContractNames;

namespace Erlang.Tests;

internal static class DiskServiceChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Selection, Refusals);
        if (!OperatingSystem.IsWindows()) return;
        test(Managed, () => DiskServiceContract.Replay(Read(Fixture), null));
        test(Linked, () => DiskServiceContract.Replay(Read(Fixture), name => Read(R.Prefix + name + R.Extension)));
    }

    private static byte[] Read(string suffix)
    {
        var assembly = typeof(DiskServiceChecks).Assembly;
        var name = assembly.GetManifestResourceNames().Single(key => key.EndsWith(suffix, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);

        return bytes.ToArray();
    }

    private static void Reject(IEnumerable<RuntimeModuleSelection> choices)
    {
        try
        {
            _ = new RuntimeLibrarySelection(choices);
        }
        catch (ArgumentException)
        {
            return;
        }
        throw new InvalidDataException(Failure);
    }

    internal static async Task Refusals()
    {
        var choices = DiskServiceContract.SelectionFor(null).ToList();
        foreach (var missing in new[] { R.Server, R.Log, R.Ets, R.Supervisor, Supervisor, R.ProcLib, R.Sys, S.Module, Posix })
            Reject(choices.Where(item => item.Module != missing));
        Reject(choices.Select(item => item.Module == R.Log ? RuntimeModuleSelection.ManagedDiskLogReader() : item));
        Reject(choices.Select(item => item.Module == R.Server ? RuntimeModuleSelection.ManagedDiskLogLookup() : item));
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = true };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(choices), options, default);
        vm.AssertManagedOnly();
        await OsContract.Exercise(
            vm,
            async caller =>
        {
            foreach (var name in new[] { R.Server, Supervisor })
            {
                var owner = await vm.Modules.Call(
                    caller,
                    R.Runtime,
                    Where,
                    A(name)
                );
                DiskServiceContract.Require(owner.Equals(A(S.Undefined)));
            }
            var lookup = await vm.Modules.Call(
                caller,
                R.Server,
                RegistryLookup,
                A(LogName)
            );
            DiskServiceContract.Require(lookup.Equals(A(S.Undefined)));
        }
        );
        vm.AssertManagedOnly();
    }
}
