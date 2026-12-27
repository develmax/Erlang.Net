using M = Erlang.DirectOtpModuleNames;
using static Erlang.Tests.LinkedOtpTestNames;
using static Erlang.Term;

namespace Erlang.Tests;

internal static class LinkedOtpChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Required, VerifyOwners);
        test(StartAndStop, () => WithServer(Lifecycle));
        test(Locations, () => WithServer(RelativePaths));
        test(Specifications, () => WithServer(ChildSpecs));
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create()
    {
        var choices = M.Linked.Select(name => RuntimeModuleSelection.Managed(name, M.Required(name))).ToList();
        foreach (string service in GenContractNames.Dependencies.Append(Supervisor).Concat(M.Linked.SelectMany(M.Required)).Distinct(StringComparer.Ordinal))
            choices.Add(RuntimeModuleSelection.Managed(service));

        return ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection(choices),
            new RuntimeLibraryStartupOptions { ManagedOnly = true },
            CancellationToken.None
        );
    }

    private static async Task WithServer(Func<ProcessContext, Task> test)
    {
        await using var runtime = await Create();
        await using var caller = new RuntimeNodeFoundationHostActor(runtime);
        await caller.InvokeAsync(async context =>
        {
            await test(context);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static ValueTask<Term> Call(
        ProcessContext context,
        string module,
        string function,
        params Term[] args
    ) => context.Runtime.Modules.Call(
        context,
        module,
        function,
        args
    );

    private static async Task VerifyOwners()
    {
        Require(M.Linked.Length == Count && M.Linked.Sum(name => M.Required(name).Length) == Dependencies);
        foreach (string module in M.Linked)
        {
            foreach (string dependency in M.Required(module))
            {
                try
                {
                    RuntimeModuleSelection.Managed(module, M.Required(module).Where(name => name != dependency));
                    throw new InvalidOperationException(Failure);
                }
                catch (ArgumentException)
                {
                    Require(M.Imports(module).Any(import => import.Module == dependency));
                }
            }
        }

        await using var runtime = await Create();
        var selected = runtime.LibrarySelection.Modules.Where(row => M.Linked.Contains(row.Module, StringComparer.Ordinal)).ToArray();
        Require(selected.Length == Count && selected.Sum(row => row.Exports.Count) == Exports);
        foreach (var row in selected)
        {
            Require(row.Backend == RuntimeModuleBackend.Managed && row.ManagedAssemblies.Count > 0);
            foreach (var (module, function, arity) in M.Imports(row.Module))
                Require(runtime.Modules.HasExport(module, function, arity));
        }
        runtime.AssertManagedOnly();
    }

    private static async Task Lifecycle(ProcessContext context)
    {
        foreach (string module in new[] { M.Name_dets_sup, M.Name_ftp_sup, M.Name_diameter_transport_sup, M.Name_megaco_tcp_accept_sup })
        {
            var start = await Call(context, module, Start);
            if (start is not TupleTerm { Items: [Atom { Name: Ok }, Pid pid] })
                throw new InvalidOperationException(Failure);
            try
            {
                Require(context.Runtime.IsAlive(pid));
                if (module != M.Name_megaco_tcp_accept_sup)
                {
                    Require(context.Runtime.WhereIs(module).Equals(pid));
                    var duplicate = await Call(context, module, Start);
                    Require(duplicate.Equals(Tuple(A(Error), Tuple(A(AlreadyStarted), pid))));
                }
                Require(await Call(
                    context,
                    Supervisor,
                    Children,
                    pid
                ) is Nil);
            }
            finally
            {
                Require(await Call(
                    context,
                    Supervisor,
                    Stop,
                    pid
                ) is Atom { Name: Ok });
                Require(!context.Runtime.IsAlive(pid));
            }
        }
    }

    private static async Task RelativePaths(ProcessContext context)
    {
        foreach (var (module, line, file) in Frames)
        {
            try
            {
                await Call(
                    context,
                    module,
                    Init,
                    A(Invalid)
                );
                throw new InvalidOperationException(Failure);
            }
            catch (ErlangException error)
            {
                var location = List(
                    Tuple(A(ErlangSourceLocationNames.File), String(file)),
                    Tuple(A(ErlangSourceLocationNames.Line), I(line))
                );
                Require(error.ExceptionClass == ErlangExceptionClasses.Error);
                Require(error.Reason.Equals(A(ErlangErrorReasons.FunctionClause)));
                Require(error.StackTraceTerm.Equals(List(Tuple(
                    A(module),
                    A(Init),
                    List(A(Invalid)),
                    location
                ))));
            }
        }
    }

    private static async Task ChildSpecs(ProcessContext context)
    {
        foreach (string module in new[] { M.Name_ssl_sup, M.Name_tls_server_sup, M.Name_tls_dist_server_sup, M.Name_dtls_sup })
        {
            var initialized = await Call(
                context,
                module,
                Init,
                Nil.Value
            );
            if (initialized is not TupleTerm { Items: [Atom { Name: Ok }, TupleTerm { Items: [MapTerm, Cons children] }] })
                throw new InvalidOperationException(Failure);
            Require(Cons.Items(children).All(spec => spec is MapTerm));
            Require(await Call(
                context,
                Supervisor,
                CheckChildren,
                children
            ) is Atom { Name: Ok });
        }
    }
}
