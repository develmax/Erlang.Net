using M = Erlang.DirectOtpModuleNames;
using static Erlang.Tests.TraversalOtpTestNames;
using static Erlang.Term;

namespace Erlang.Tests;

internal static class TraversalOtpChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Requires, VerifyOwners);
        test(LongInput, () => WithModules(Tokens));
        test(Replacements, () => WithModules(Labels));
        test(MapSites, () => WithModules(MapFrames));
        test(Comprehension, () => WithModules(CollectFrames));
        test(Handler, () => WithModules(Events, true));
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create(bool events = false)
    {
        var choices = M.Traversal.Select(name => RuntimeModuleSelection.Managed(name, M.Required(name))).ToList();
        if (events)
        {
            foreach (string name in GenContractNames.Dependencies.Append(GenEvent))
                choices.Add(RuntimeModuleSelection.Managed(name));
        }
        else
        {
            choices.Add(RuntimeModuleSelection.Managed(Lists));
        }

        return ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection(choices),
            new RuntimeLibraryStartupOptions { ManagedOnly = true },
            CancellationToken.None
        );
    }

    private static async Task WithModules(Func<ProcessContext, Task> test, bool events = false)
    {
        await using var runtime = await Create(events);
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
        Require(M.Traversal.Length == ModuleCount);
        foreach (string module in M.Traversal)
        {
            if (module == M.Name_ct_master_status)
            {
                Require(M.Required(module).Length == 0);
                continue;
            }
            Require(M.Required(module) is [Lists]);
            try
            {
                RuntimeModuleSelection.Managed(module);
                throw new InvalidOperationException(Failure);
            }
            catch (ArgumentException)
            {
                Require(M.Imports(module).All(import => import.Module == Lists));
            }
        }
        await using var runtime = await Create();
        var selected = runtime.LibrarySelection.Modules.Where(row => M.Traversal.Contains(row.Module, StringComparer.Ordinal)).ToArray();
        Require(selected.Length == ModuleCount && selected.Sum(row => row.Exports.Count) == ExportCount);
        Require(!runtime.Modules.HasExport(M.Name_beam_utils, Label, 3));
        Require(!runtime.Modules.HasExport(M.Name_beam_flatten, Function, 1));
        Require(!runtime.Modules.HasExport(M.Name_xmerl_b64Bin_scan, Scan, 2));
        runtime.AssertManagedOnly();
    }

    private static async Task Tokens(ProcessContext context)
    {
        Term input = String(new string('Q', Length));
        Term tokens = await Call(
            context,
            M.Name_xmerl_b64Bin_scan,
            Scan,
            input
        );
        Term expected = Tuple(A(Category), I(1), I('Q'));
        for (int i = 0; i < Length; i++)
        {
            if (tokens is not Cons cell || !cell.Head.Equals(expected))
                throw new InvalidOperationException(Failure);
            tokens = cell.Tail;
        }
        Require(tokens.Equals(List(Tuple(A(End), I(1), A(End)))));
    }

    private static async Task Labels(ProcessContext context)
    {
        var called = new List<Term>();
        var fallback = new FunctionTerm(1, (execution, arguments) =>
        {
            called.Add(arguments[0]);

            return ValueTask.FromResult<Term>(Tuple(A(Ok), arguments[0]));
        });

        static Term Target(Term label) => Tuple(A(Flag), label);

        static Term Select(Term fail, Term values) => Tuple(
            A(Selector),
            I(0),
            I(1),
            Target(fail),
            values
        );
        var values = List(
            Target(I(42)),
            Target(I(3)),
            A(Invalid),
            Target(I(2))
        );
        var translated = List(
            Target(I(7)),
            Target(Tuple(A(Ok), I(3))),
            A(Invalid),
            Target(Tuple(A(Ok), I(2)))
        );
        var result = await Call(
            context,
            M.Name_beam_utils,
            Replace,
            List(Select(I(4), values)),
            Nil.Value,
            new MapTerm(new Dictionary<Term, Term> { [I(42)] = I(7) }),
            fallback
        );
        Require(result.Equals(List(Select(Tuple(A(Ok), I(4)), translated))));
        Require(called.SequenceEqual(new Term[] { I(3), I(2), I(4) }));
    }

    private static Term Frame(
        string module,
        string name,
        Term arity,
        int line
    ) => Tuple(
        A(module),
        A(name),
        arity,
        List(Tuple(A(ErlangSourceLocationNames.File), String(module + Extension)), Tuple(A(ErlangSourceLocationNames.Line), I(line)))
    );

    private static async Task MapFrames(ProcessContext context)
    {
        var invalid = A(Invalid);
        var callback = new FunctionTerm(
            1,
            (execution, arguments) => arguments[0].Equals(invalid)
            ? throw new ErlangException(invalid)
            : ValueTask.FromResult(arguments[0])
        );
        var top = Frame(
            Lists,
            Map,
            I(2),
            2384
        );
        var next = Frame(
            Lists,
            MapHelper,
            I(2),
            2389
        );
        for (int count = 0; count < 8; count++)
        {
            var input = Cons.From(Enumerable.Repeat<Term>(I(0), count).Append(invalid));
            try
            {
                await Call(
                    context,
                    Lists,
                    Map,
                    callback,
                    input
                );
                throw new InvalidOperationException(Failure);
            }
            catch (ErlangException error)
            {
                Require(error.Reason.Equals(invalid));
                Require(error.StackTraceTerm.Equals(Cons.From(Enumerable.Repeat(next, Math.Min(count, 2)).Append(top))));
            }
        }
    }

    private static async Task CollectFrames(ProcessContext context)
    {
        const string module = M.Name_beam_flatten;
        Term good = Tuple(
            A(Function),
            A(Ok),
            I(0),
            I(1),
            Nil.Value
        );
        Term bad = A(Invalid);
        Term functions = Cons.From(Enumerable.Repeat(good, 30).Append(bad));
        try
        {
            await Call(
                context,
                module,
                Flatten,
                Tuple(
                    A(Ok),
                    Nil.Value,
                    Nil.Value,
                    Nil.Value,
                    functions,
                    I(4)
                ),
                Nil.Value
            );
            throw new InvalidOperationException(Failure);
        }
        catch (ErlangException error)
        {
            Term collect = Frame(
                module,
                Collector,
                I(1),
                35
            );
            Require(error.Reason.Equals(A(ErlangErrorReasons.FunctionClause)));
            Require(error.StackTraceTerm.Equals(List(
                Frame(
                    module,
                    Function,
                    List(bad),
                    37
                ),
                collect,
                collect,
                Frame(
                    module,
                    Flatten,
                    I(2),
                    35
                )
            )));
        }
    }

    private static async Task Events(ProcessContext context)
    {
        var result = await Call(context, GenEvent, Start);
        if (result is not TupleTerm { Items: [Atom { Name: Ok }, Pid pid] })
            throw new InvalidOperationException(Failure);
        var handler = A(M.Name_ct_master_status);
        var success = A(Ok);
        try
        {
            Require((await Call(
                context,
                GenEvent,
                Add,
                pid,
                handler,
                Nil.Value
            )).Equals(success));
            Term record = Tuple(
                A(Event),
                A(Start),
                A(Ok),
                I(1)
            );
            Require((await Call(
                context,
                GenEvent,
                Notify,
                pid,
                record
            )).Equals(success));
            Require((await Call(
                context,
                GenEvent,
                Current,
                pid
            )).Equals(List(handler)));
            Require((await Call(
                context,
                GenEvent,
                Query,
                pid,
                handler,
                Nil.Value
            )).Equals(success));
            Require((await Call(
                context,
                GenEvent,
                Remove,
                pid,
                handler,
                Nil.Value
            )).Equals(success));
            Require(await Call(
                context,
                GenEvent,
                Current,
                pid
            ) is Nil);
        }
        finally
        {
            Require((await Call(
                context,
                GenEvent,
                Stop,
                pid
            )).Equals(success));
        }
    }
}
