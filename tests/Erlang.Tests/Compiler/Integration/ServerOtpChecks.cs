using M = Erlang.DirectOtpModuleNames;
using G = Erlang.Tests.GenContractNames;
using S = Erlang.Tests.LinkedOtpTestNames;
using V = Erlang.Tests.ServiceOtpTestNames;
using C = Erlang.Tests.ControlOtpTestNames;
using static Erlang.Tests.ServerOtpTestNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static partial class ServerOtpChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Owners, VerifyOwners);
        test(ServerOtpTestNames.Monitor, () => Run(NodeCounts));
        test(Prefix, () => Run(PrefixFrames));
        test(LocalRpc, () => Run(DebuggerTable));
        test(Watcher, () => Run(HandlerDown));
        test(Filtering, () => Run(RemoteFilter));
        test(Supervisors, () => Run(Children));
        test(Rollback, () => Run(MissingWorker));
        test(Cache, () => Run(OrderedSession));
        test(Settings, () => Run(SessionManager));
        test(Tftp, () => Run(Comprehension));
        test(Dtls, () => Run(MapFailure));
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create()
    {
        string[] additional = [M.Name_logger_config, M.Name_megaco_misc_sup, M.Name_megaco_trans_sup, M.Name_megaco_tcp_accept_sup];
        var selected = M.Server.Concat(additional).Select(name => RuntimeModuleSelection.Managed(name, M.Required(name))).ToList();
        var dependencies = selected.SelectMany(item => item.Dependencies).ToHashSet(StringComparer.Ordinal);
        dependencies.UnionWith(G.Dependencies);
        dependencies.UnionWith([Network, Erpc, V.GenEvent]);
        foreach (string name in dependencies)
            selected.Add(name == CalendarModule
                ? RuntimeModuleSelection.Managed(name, [G.ErlangModule, V.ListModule, Proplists])
                : RuntimeModuleSelection.Managed(name));

        return ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection(selected),
            new RuntimeLibraryStartupOptions { ManagedOnly = true },
            CancellationToken.None
        );
    }

    private static async Task Run(Func<ProcessContext, Task> test)
    {
        await using var runtime = await Create();
        await using var caller = new RuntimeNodeFoundationHostActor(runtime);
        await caller.InvokeAsync(async context =>
        {
            context.TrapExits = true;
            Term logger = await Call(
                context,
                M.Name_logger_config,
                C.New,
                A(V.Logger)
            );
            var threshold = new MapTerm(new Dictionary<Term, Term> { [A(V.Level)] = A(V.Emergency) });
            Require((await Call(
                context,
                M.Name_logger_config,
                V.Set,
                logger,
                A(V.Primary),
                threshold
            )).Equals(A(G.Ok)));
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
        Require(M.Server.Length == Count);
        int refused = 0;
        foreach (string module in M.Server)
        {
            var names = M.Required(module);
            foreach (string missing in names)
            {
                try
                {
                    RuntimeModuleSelection.Managed(module, names.Where(name => name != missing));
                    throw new InvalidOperationException(Failure);
                }
                catch (ArgumentException)
                {
                    refused++;
                }
            }
        }
        Require(refused == Required);
        await using var runtime = await Create();
        var rows = runtime.LibrarySelection.Modules.Where(row => M.Server.Contains(row.Module, StringComparer.Ordinal)).ToArray();
        Require(rows.Length == Count && rows.Sum(row => row.Exports.Count) == Exports);
        Require(rows.All(row => row.Backend == RuntimeModuleBackend.Managed && row.ManagedAssemblies.Count > 0));
        foreach (var (module, function, arity) in Private)
            Require(!runtime.Modules.HasExport(module, function, arity));
        runtime.AssertManagedOnly();
    }

    private static Term Frame(
        string module,
        string function,
        Term arguments,
        string file,
        int line
    ) =>
        Tuple(
            A(module),
            A(function),
            arguments,
            List(Tuple(A(ErlangSourceLocationNames.File), String(file)), Tuple(A(ErlangSourceLocationNames.Line), I(line)))
        );

    private static async Task CheckException(Func<ValueTask<Term>> action, Term expected, Term trace)
    {
        try
        {
            await action();
            throw new InvalidOperationException(Failure);
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == G.Error && error.Reason.Equals(expected) && error.StackTraceTerm.Equals(trace));
        }
    }

    private static async Task PrefixFrames(ProcessContext context)
    {
        ValueTask<Term> Check(Term first, Term second) => Call(
            context,
            V.ListModule,
            ListPrefix,
            first,
            second
        );
        Term tail = A(S.Invalid);
        var improper = new Cons(I(1), tail);
        Require((await Check(List(new FloatTerm(1)), improper)).Equals(A(False)));
        Require((await Check(Nil.Value, improper)).Equals(A(True)));
        await CheckException(
            () => Check(improper, List(I(1))),
            A(ErlangErrorReasons.FunctionClause),
            List(Frame(
                V.ListModule,
                ListPrefix,
                List(tail, Nil.Value),
                V.ListFile,
                383
            ))
        );
    }

    private static async Task OrderedSession(ProcessContext context)
    {
        const string module = M.Name_ssl_client_session_cache_db;
        var table = await Call(
            context,
            module,
            G.Init,
            Nil.Value
        );
        var key = Tuple(A(Peer), I(2));
        var value = A(G.Mark);
        try
        {
            Require((await Call(
                context,
                module,
                V.Update,
                table,
                key,
                value
            )).Equals(A(True)));
            Require((await Call(
                context,
                module,
                V.Lookup,
                table,
                key
            )).Equals(value));
            await CheckException(
                () => Call(
                    context,
                    module,
                    V.Lookup,
                    table,
                    Tuple(A(Peer), new FloatTerm(2))
                ),
                Tuple(A(Tag), List(Tuple(key, value))),
                List(Frame(
                    module,
                    V.Lookup,
                    I(2),
                    CacheFile,
                    60
                ))
            );
            Require((await Call(
                context,
                module,
                Fold,
                A(S.Invalid),
                value,
                table
            )).Equals(value));
        }
        finally
        {
            Require((await Call(
                context,
                module,
                Terminate,
                table
            )).Equals(A(True)));
        }
        Require((await Call(
            context,
            module,
            V.Lookup,
            table,
            key
        )).Equals(A(Undefined)));
    }

    private static async Task Comprehension(ProcessContext context)
    {
        const string module = M.Name_tftp_sup;
        var options = List(Tuple(A(PortOption), I(23)));
        var child = Tuple(A(Daemon), options);
        var tail = A(S.Invalid);
        Term lambda = Frame(
            module,
            Projection,
            I(2),
            TftpFile,
            ProjectionLine
        );
        Term parent = Frame(
            module,
            G.Init,
            I(1),
            TftpFile,
            ProjectionLine
        );
        foreach (var retained in new[] { 0, 1, 3 })
        {
            Term input = Cons.From(Enumerable.Repeat<Term>(child, retained).Append(A(G.Mark)), tail);
            await CheckException(
                () => Call(
                    context,
                    module,
                    G.Init,
                    List(input)
                ),
                Tuple(A(ErlangErrorReasons.BadGenerator), tail),
                retained == 0 ? List(lambda, parent) : List(lambda, lambda, parent)
            );
        }
    }

    private static async Task MapFailure(ProcessContext context)
    {
        var bad = A(S.Invalid);
        var receiver = List(
            I(1),
            I(2),
            I(3),
            I(4),
            Tuple(bad, I(5), I(6)),
            I(7),
            I(8)
        );
        var reason = Tuple(A(ErlangErrorReasons.BadMap), bad);
        await CheckException(
            () => Call(
                context,
                M.Name_dtls_connection_sup,
                StartChild,
                receiver
            ),
            reason,
            List(Tuple(
                A(M.Name_dtls_connection_sup),
                A(StartChild),
                I(3),
                Nil.Value
            ))
        );
        await CheckException(
            () => Call(
                context,
                M.Name_tls_dyn_connection_sup,
                S.Start,
                Nil.Value,
                receiver
            ),
            reason,
            List(Tuple(
                A(M.Name_tls_dyn_connection_sup),
                A(S.Start),
                I(2),
                Nil.Value
            ))
        );
    }
}
