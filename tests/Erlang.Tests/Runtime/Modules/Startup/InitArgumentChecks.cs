using static Erlang.Tests.StartupEnvironmentNames;

namespace Erlang.Tests;

internal static class InitArgumentChecks
{
    internal const string Name = "runtime/startup-environment/managed-init-arguments";
    private const string All = "get_arguments";
    private const string HomeDrive = "HOMEDRIVE";
    private const string HomePath = "HOMEPATH";

    internal static async Task Check()
    {
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(Runtime), RuntimeModuleSelection.ManagedInitArguments()]),
            new RuntimeLibraryStartupOptions { ManagedOnly = true },
            default
        );
        vm.AssertManagedOnly();
        var selection = vm.LibrarySelection.Modules.Single(item => item.Module == Init);
        OsContract.Require(selection.Backend == RuntimeModuleBackend.Managed && selection.InputSha256 == null
            && selection.RegistryImports.Count == 0 && selection.Exports.Count == 2
            && selection.Exports.Any(item => item.Name == All && item.Arity == 0));
        string? home = Environment.GetEnvironmentVariable(HomeVariable);
        if (OperatingSystem.IsWindows())
        {
            var drive = Environment.GetEnvironmentVariable(HomeDrive);
            var path = Environment.GetEnvironmentVariable(HomePath);
            home = drive != null && path != null ? drive + path
                : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify);
        }
        Term expected = home == null ? Nil.Value : Term.List(Term.Tuple(Term.A(Home), Term.List(Term.String(home))));
        await OsContract.Exercise(
            vm,
            async caller =>
        {
            var actual = await vm.Modules.Call(caller, Init, All);
            OsContract.Require(actual.Equals(expected));
            var single = await vm.Modules.Call(
                caller,
                Init,
                Argument,
                Term.A(Home)
            );
            Term byName = home == null ? Term.A(Error) : Term.Tuple(Term.A(Ok), Term.List(Term.List(Term.String(home))));
            OsContract.Require(single.Equals(byName));
            vm.Send(vm.InitializationPid, Term.Tuple(caller.Self, Term.A(All)));
            var result = await caller.ReceiveAsync(message => message is TupleTerm { Items: [Atom { Name: Init }, _] }
                ? message : null);
            OsContract.Require(result!.Equals(Term.Tuple(Term.A(Init), expected)));
        }
        );
        vm.AssertManagedOnly();
    }
}
