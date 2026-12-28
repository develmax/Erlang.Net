using System.Runtime.ExceptionServices;
using static Erlang.Tests.StartupEnvironmentNames;

namespace Erlang.Tests;

internal static class StartupEnvironmentChecks
{
    private static RuntimeLibrarySelection Selection()
        => new(FilenameContract.Selection(null));

    private static void Require(bool valid)
    {
        if (!valid)
            throw new InvalidDataException(Failure);
    }

    private static async Task Exercise(bool server, Func<ProcessContext, Task> body)
    {
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(Selection(),
            new RuntimeLibraryStartupOptions { ManagedOnly = true, StartWorkingDirectoryServer = server }, default);
        vm.AssertManagedOnly();
        Require((vm.WhereIs(Name) is Pid) == server);
        Exception? failure = null;
        var caller = vm.Spawn(async context =>
        {
            try
            {
                await body(context);
            }
            catch (Exception error)
            {
                failure = error;
            }

            return Nil.Value;
        });

        var reason = await caller.Completion.WaitAsync(TimeSpan.FromSeconds(30));
        if (failure is not null)
            ExceptionDispatchInfo.Capture(failure).Throw();
        Require(reason is Atom { Name: Normal });
        vm.AssertManagedOnly();
    }

    internal static Task EnvironmentSelection() => Exercise(
        false,
        async context =>
    {
        var vm = context.Runtime;
        foreach (var (name, count) in new[] { (Os, 20), (Init, 1) })
        {
            var entry = vm.LibrarySelection.Modules.Single(module => module.Module == name);
            Require(entry.Backend == RuntimeModuleBackend.Managed && entry.ManagedAssemblies.Count > 0
                && entry.Exports.Count == count && entry.RegistryImports.Count == 0 && entry.InputSha256 is null);
        }

        var type = await vm.Modules.Call(context, Os, SystemType);
        Require(type is TupleTerm { Items: [Atom, Atom] });
        var invalid = await vm.Modules.Call(
            context,
            Init,
            Argument,
            Term.A(Variable)
        );
        Require(invalid is Atom { Name: Error });
        var home = await vm.Modules.Call(
            context,
            Init,
            Argument,
            Term.A(Home)
        );
        if (OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable(HomeVariable) != null)
            Require(home is TupleTerm { Items: [Atom { Name: Ok }, Cons { Head: Cons { Head: Cons, Tail: Nil }, Tail: Nil }] });
        else
            Require(home is Atom { Name: Error });

        string? previous = Environment.GetEnvironmentVariable(Variable);
        var key = Term.String(Variable);
        var marker = Term.String(Marker);
        Require(await vm.Modules.Call(
            context,
            Os,
            Put,
            key,
            marker
        ) is Atom { Name: True });
        Require((await vm.Modules.Call(
            context,
            Os,
            Get,
            key
        )).Equals(marker));
        Require(await vm.Modules.Call(
            context,
            Os,
            Unset,
            key
        ) is Atom { Name: True });
        Require(await vm.Modules.Call(
            context,
            Os,
            Get,
            key
        ) is Atom { Name: False });
        Require(Environment.GetEnvironmentVariable(Variable) == previous);
    }
    );

    internal static Task HostDirectory() => Exercise(
        true,
        async context =>
    {
        ValueTask<Term> Read(params Term[] args) => context.Runtime.Modules.Call(
            context,
            FileApi,
            GetCwd,
            args
        );
        string expected = Environment.CurrentDirectory;
        if (OperatingSystem.IsWindows())
        {
            expected = expected.Replace('\\', '/');
            if (expected.Length >= 2 && expected[1] == ':')
                expected = char.ToLowerInvariant(expected[0]) + expected[1..];
        }
        var answer = Term.Tuple(Term.A(Ok), Term.String(expected));
        Require((await Read()).Equals(answer));
        if (OperatingSystem.IsWindows() && expected.Length >= 2 && expected[1] == ':')
        {
            Require((await Read(Term.String(expected[..2]))).Equals(answer));
            Require((await Read(Term.String(expected[..2].ToUpperInvariant()))).Equals(answer));
        }
        if (OperatingSystem.IsWindows() && new DriveInfo(FirstDrive).DriveType is DriveType.Unknown or DriveType.NoRootDirectory)
            Require((await Read(Term.String(FirstDrive))).Equals(Term.Tuple(Term.A(Error), Term.A(Denied))));
        Require((await Read(Term.String(InvalidDrive))).Equals(Term.Tuple(Term.A(Error), Term.A(BadDrive))));
        Require((await Read(Nil.Value)).Equals(Term.Tuple(Term.A(Error), Term.A(BadArgument))));
        Require((await Read(new BitString("d:"u8.ToArray()))).Equals(Term.Tuple(Term.A(Error), Term.A(BadArgument))));
    }
    );

    internal static Task Controlled() => Exercise(
        false,
        async context =>
    {
        var vm = context.Runtime;
        var expected = Term.Tuple(Term.A(Ok), Term.String(CallerDirectory));
        var server = vm.Spawn(async request =>
        {
            var message = await request.ReceiveAsync(value => value);
            if (message is not TupleTerm
                {
                    Items: [Atom { Name: Call }, TupleTerm { Items: [Pid caller, ReferenceTerm tag] },
                    TupleTerm { Items: [Atom { Name: GetCwd }] }]
                } || !caller.Equals(context.Self))
                throw new InvalidDataException(Failure);

            vm.Send(caller, Term.Tuple(tag, expected));

            return Nil.Value;
        });
        vm.Register(Name, server.Pid);
        Require((await vm.Modules.Call(context, FileApi, GetCwd)).Equals(expected));
        Require(await server.Completion is Atom { Name: Normal });
    }
    );

    internal static async Task Missing()
    {
        foreach (var name in new[] { Os, Init })
        {
            bool refused = false;
            try
            {
                _ = RuntimeModuleSelection.Managed(name);
            }
            catch (ArgumentException)
            {
                refused = true;
            }
            Require(refused);
        }

        var options = new RuntimeLibraryStartupOptions { ManagedOnly = true, StartWorkingDirectoryServer = true };
        try
        {
            await using var incomplete = await ProcessRuntime.CreateWithOptionsAsync(
                new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(Runtime)]), options, default);
        }
        catch (InvalidOperationException error) when (error.Message.Contains(GenServer, StringComparison.Ordinal))
        {
            return;
        }

        throw new InvalidDataException(Failure);
    }
}
