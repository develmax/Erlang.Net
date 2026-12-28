using static Erlang.Tests.OsContractNames;

namespace Erlang.Tests;

internal static partial class OsContract
{
    internal static async Task Refusals()
    {
        foreach (var missing in FilenameContractNames.OsDependencies)
        {
            try
            {
                _ = RuntimeModuleSelection.Managed(Module, FilenameContractNames.OsDependencies.Where(name => name != missing));
            }
            catch (ArgumentException)
            {
                continue;
            }
            throw new InvalidDataException(Failure);
        }

        var selection = new RuntimeLibrarySelection(FilenameContract.Selection(null));
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = true, StartWorkingDirectoryServer = true };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(selection, options, default);
        await Exercise(
            vm,
            async context =>
        {
            var result = await vm.Modules.Call(
                context,
                FileApi,
                ReadFile,
                Term.String(Probe)
            );
            Require(result.Equals(Term.Tuple(Term.A(Error), Term.A(Unsupported))));
        }
        );
        vm.AssertManagedOnly();

        try
        {
            var metadata = new RuntimeLibraryStartupOptions { ManagedOnly = true, StartFileMetadataServer = true };
            await using var incomplete = await ProcessRuntime.CreateWithOptionsAsync(selection, metadata, default);
        }
        catch (InvalidOperationException error) when (error.Message.Contains(PrimFile, StringComparison.Ordinal))
        {
            return;
        }
        throw new InvalidDataException(Failure);
    }

    internal static async Task CommandRefusal()
    {
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = true };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(Selection(null)), options, default);
        vm.AssertManagedOnly();
        await Exercise(
            vm,
            async context =>
        {
            var shell = OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, WindowsShell) : UnixShell;
            await vm.Modules.Call(
                context,
                Persistent,
                Put,
                Term.A(ShellKey),
                Term.String(shell)
            );
            try
            {
                // OTP accepts nested Unicode command lists. Correct parsing must reach
                // the policy boundary, without executing the external command.
                var command = Term.List(Term.I('e'), Term.List(Term.I('c'), Term.I('h')), Term.I('o'));
                await vm.Modules.Call(
                    context,
                    Module,
                    Command,
                    command
                );
            }
            catch (ManagedOnlyViolationException violation) when (violation.Operation == RefusedPort)
            {
                Require(ReferenceEquals(violation, vm.FirstManagedOnlyViolation));

                return;
            }
            throw new InvalidDataException(Failure);
        }
        );
        try
        {
            vm.AssertManagedOnly();
        }
        catch (InvalidOperationException error) when (error.InnerException is ManagedOnlyViolationException { Operation: RefusedPort })
        {
            return;
        }

        throw new InvalidDataException(Failure);
    }
}
