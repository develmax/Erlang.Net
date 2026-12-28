using static Erlang.Term;
using static Erlang.Tests.SafeSupervisorNames;
using D = Erlang.Tests.DiskServiceNames;
using R = Erlang.Tests.DiskReaderNames;
using S = Erlang.Tests.DiskStorageContractNames;

namespace Erlang.Tests;

internal static class SafeSupervisorChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(SelectionTest, Refusals);
        if (!OperatingSystem.IsWindows()) return;
        test(EnvironmentTest, () => Run(EnvironmentCase));
        test(ControllerTest, () => Run(ControllerCase));
        test(OwnersTest, () => Run(OwnersCase));
        test(LinkedTest, () => Run(OwnersCase, name => Read(R.Prefix + name + R.Extension)));
    }

    private static Task Run(string mode, Func<string, byte[]>? image = null)
        => SafeSupervisorContract.Replay(mode, Read(Prefix + mode + Extension), image);

    private static byte[] Read(string suffix)
    {
        var assembly = typeof(SafeSupervisorChecks).Assembly;
        var name = assembly.GetManifestResourceNames().Single(key => key.EndsWith(suffix, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);

        return bytes.ToArray();
    }

    private static void Reject(Func<object> action)
    {
        try
        {
            _ = action();
        }
        catch (ArgumentException)
        {
            return;
        }
        throw new InvalidDataException(Failure);
    }

    internal static async Task Refusals()
    {
        var profile = SafeSupervisorContract.Selection(null).ToArray();
        foreach (var name in new[] { Kernel, Controller })
        {
            Reject(() => RuntimeModuleSelection.Managed(name));
            Reject(() => RuntimeModuleSelection.Managed(name, profile.Select(choice => choice.Module)));
        }
        foreach (var missing in new[] { Controller, Application, R.Runtime, R.Ets, Init, S.Library, Gen })
            Reject(() => new RuntimeLibrarySelection(profile.Where(item => item.Module != missing)));
        Reject(() => new RuntimeLibrarySelection(profile.Select(item =>
            item.Module == Init ? RuntimeModuleSelection.Managed(Init, [R.Runtime]) : item)));
        Reject(() => new RuntimeLibrarySelection(profile.Select(item =>
            item.Module == S.Library ? RuntimeModuleSelection.ManagedIoLibScan() : item)));
        foreach (var init in new[] { RuntimeModuleSelection.ManagedLoaderInit(), RuntimeModuleSelection.ManagedCodeLoaderInit() })
            _ = new RuntimeLibrarySelection(profile.Select(item => item.Module == Init ? init : item));

        var startup = new RuntimeLibraryStartupOptions { ManagedOnly = true };
        var chosen = new RuntimeLibrarySelection(profile);
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(chosen, startup, default);
        vm.AssertManagedOnly();
        await OsContract.Exercise(
            vm,
            async caller =>
            {
                foreach (var name in new[] { Controller, Safe, R.Server, D.Supervisor })
                {
                    var owner = await vm.Modules.Call(
                        caller,
                        R.Runtime,
                        D.Where,
                        A(name)
                    );
                    SafeSupervisorContract.Require(owner.Equals(A(S.Undefined)));
                }
                foreach (var argument in new Term[] { Nil.Value, A(OnLoad) })
                {
                    try
                    {
                        _ = await vm.Modules.Call(
                            caller,
                            Kernel,
                            Init,
                            argument
                        );
                        throw new InvalidDataException(Failure);
                    }
                    catch (ErlangException failure) when (failure.Reason.Equals(Term.Tuple(A(Unsupported), argument)))
                    {
                    }
                }
                await new SafeSupervisorContract(caller, Term.Tuple(A(Application), A(Kernel), Nil.Value)).Portable();
            }
        );
        vm.AssertManagedOnly();
    }
}
