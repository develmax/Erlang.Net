using M = Erlang.DirectOtpModuleNames;
using S = Erlang.Tests.LinkedOtpTestNames;
using G = Erlang.Tests.GenContractNames;
using C = Erlang.Tests.ControlOtpTestNames;
using static Erlang.Tests.ServiceOtpTestNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static partial class ServiceOtpChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Owners, VerifyOwners);
        test(Lists, () => Run(KeyFrames));
        test(Alarm, () => Run(EventManager));
        test(MissingLogger, () => Run(WithoutConfig, false));
        test(MissingReport, () => Run(WithoutReporter, false));
        test(Startup, () => Run(InitFailure));
        test(Worker, () => Run(Children));
        test(Cache, () => Run(Sessions));
        test(Timers, () => Run(Backoff));
        test(Settings, () => Run(Overrides));
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create(bool configure)
    {
        var selected = M.Service.Where(name => configure || name != M.Name_logger_config)
            .Select(name => RuntimeModuleSelection.Managed(name, M.Required(name))).ToList();
        var required = selected.SelectMany(row => row.Dependencies).ToHashSet(StringComparer.Ordinal);
        required.UnionWith(G.Dependencies);
        required.UnionWith([CommonTest, Logger]);
        foreach (string name in required)
            selected.Add(name == M.Name_diameter_transport_sup
                ? RuntimeModuleSelection.Managed(name, [S.Supervisor])
                : RuntimeModuleSelection.Managed(name));

        return ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection(selected),
            new RuntimeLibraryStartupOptions { ManagedOnly = true },
            CancellationToken.None
        );
    }

    private static async Task Run(Func<ProcessContext, Task> test, bool configure = true)
    {
        await using var runtime = await Create(configure);
        await using var caller = new RuntimeNodeFoundationHostActor(runtime);
        await caller.InvokeAsync(async context =>
        {
            context.TrapExits = true;
            if (configure)
                await Configure(context);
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
        Require(M.Service.Length == Count);
        int refused = 0;
        foreach (string module in M.Service)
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
        await using var runtime = await Create(true);
        var rows = runtime.LibrarySelection.Modules.Where(row => M.Service.Contains(row.Module, StringComparer.Ordinal)).ToArray();
        Require(rows.Length == Count && rows.Sum(row => row.Exports.Count) == Exports);
        Require(rows.All(row => row.Backend == RuntimeModuleBackend.Managed && row.ManagedAssemblies.Count > 0));
        foreach (var (name, function, arity) in Private)
            Require(!runtime.Modules.HasExport(name, function, arity));
        runtime.AssertManagedOnly();
    }

    private static Term Frame(string function, Term arguments, int line) =>
        Tuple(
            A(ListModule),
            A(function),
            arguments,
            List(Tuple(A(ErlangSourceLocationNames.File), String(ListFile)), Tuple(A(ErlangSourceLocationNames.Line), I(line)))
        );

    private static async Task KeyFrames(ProcessContext context)
    {
        var tail = A(S.Invalid);
        var prefix = A(G.Mark);
        var source = new Cons(prefix, new Cons(I(4), tail));
        var value = Tuple(I(1), prefix);
        var replacement = Tuple(prefix);
        var matching = new Cons(value, tail);
        var key = new FloatTerm(1);
        foreach (var (function, helper, arity, line, caller) in Keys)
        {
            bool take = function == KeyTake;
            bool replace = arity == 4;
            Term[] args = replace ? [key, I(1), source, replacement] : [key, I(1), source];
            try
            {
                await Call(
                    context,
                    ListModule,
                    function,
                    args
                );
                throw new InvalidOperationException(Failure);
            }
            catch (ErlangException error)
            {
                args[2] = tail;
                var actual = take ? List(
                    key,
                    I(1),
                    tail,
                    List(I(4), prefix)
                ) : Cons.From(args);
                Term first = Frame(helper, actual, line);
                Term trace = take ? List(first) : List(first, Frame(helper, I(args.Length), caller));
                Require(error.Reason.Equals(A(ErlangErrorReasons.FunctionClause)));
                Require(error.StackTraceTerm.Equals(trace));
            }

            args[2] = matching;
            Term expected = take ? Tuple(A(Value), value, tail) : replace ? new Cons(replacement, tail) : tail;
            Require((await Call(
                context,
                ListModule,
                function,
                args
            )).Equals(expected));
        }
    }

    private static async Task Sessions(ProcessContext context)
    {
        const string module = M.Name_ssl_server_session_cache_db;
        var empty = await Call(
            context,
            module,
            G.Init,
            Nil.Value
        );
        var value = Tuple(A(G.Mark), I(2));
        var full = await Call(
            context,
            module,
            Update,
            empty,
            I(1),
            value
        );
        var key = new FloatTerm(1);
        Require((await Call(
            context,
            module,
            Lookup,
            full,
            key
        )).Equals(value));
        Require((await Call(
            context,
            module,
            Size,
            full
        )).Equals(I(1)));
        try
        {
            await Call(
                context,
                module,
                Update,
                full,
                key,
                Nil.Value
            );
            throw new InvalidOperationException(Failure);
        }
        catch (ErlangException error)
        {
            Require(error.Reason.Equals(Tuple(A(Exists), key)));
        }
        Require((await Call(
            context,
            module,
            C.Delete,
            full,
            key
        )).Equals(empty));
    }

    private static async Task Backoff(ProcessContext context)
    {
        const string module = M.Name_megaco_timer;
        var wait = new Integer(System.Numerics.BigInteger.One << 130);
        var next = new Integer(wait.Value * 2 - 3);
        var timer = Tuple(
            A(TimerTag),
            wait,
            I(2),
            I(-3),
            I(2)
        );
        var updated = Tuple(
            A(TimerTag),
            next,
            I(2),
            I(-3),
            I(1)
        );
        Require((await Call(
            context,
            module,
            Verify,
            timer
        )).Equals(A(True)));
        Require((await Call(
            context,
            module,
            Restart,
            timer
        )).Equals(Tuple(next, updated)));
        Require((await Call(
            context,
            module,
            Restart,
            Tuple(updated, A(G.TimeoutAtom))
        )).Equals(
            Tuple(new Integer(next.Value * 2 - 3), A(G.TimeoutAtom))));
        Require((await Call(
            context,
            module,
            Verify,
            Tuple(A(TimerTag), wait)
        )).Equals(A(False)));
    }
}
