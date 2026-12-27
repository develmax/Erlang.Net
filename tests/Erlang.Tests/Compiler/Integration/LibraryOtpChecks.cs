using M = Erlang.DirectOtpModuleNames;
using G = Erlang.Tests.GenContractNames;
using V = Erlang.Tests.ServiceOtpTestNames;
using static Erlang.Tests.LibraryOtpTestNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static class LibraryOtpChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Owners, VerifyOwners);
        test(Narrow, VerifyProjection);
        test(Wide, () => Run(VerifyMask));
        test(Arithmetic, () => Run(VerifyRanges));
        test(Recurse, () => Run(VerifyDepth));
        test(Shadow, () => Run(VerifyShadowing));
        test(Prefix, () => Run(VerifyRewrite));
        test(Filter, () => Run(VerifyStrip));
        test(Graph, () => Run(VerifyGraph));
        test(Fold, () => Run(VerifyExpansion));
        test(Listener, () => Run(VerifyListener));
        test(Document, () => Run(VerifyDocument));
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create()
    {
        string[] selected = [.. M.Library, M.Name_logger_config];
        var options = selected.Select(name => RuntimeModuleSelection.Managed(name, M.Required(name))).ToList();
        var dependencies = options.SelectMany(item => item.Dependencies).ToHashSet(StringComparer.Ordinal);
        dependencies.UnionWith(G.Dependencies);
        dependencies.UnionWith([V.GenEvent, V.Logger]);
        dependencies.ExceptWith(selected);
        Require(dependencies.Remove(CerlNames.Module));
        options.Add(RuntimeModuleSelection.Managed(CerlNames.Module, CerlNames.Dependencies));
        foreach (string name in dependencies.Order(StringComparer.Ordinal))
            options.Add(RuntimeModuleSelection.Managed(name));

        return ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection(options),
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
        Require(M.Library.Length == Count);
        int refused = 0;
        foreach (string module in M.Library)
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
        Require(refused == Required && Private.Length == Helpers);
        await using var runtime = await Create();
        var rows = runtime.LibrarySelection.Modules.Where(row => M.Library.Contains(row.Module, StringComparer.Ordinal)).ToArray();
        Require(rows.Length == Count && rows.Sum(row => row.Exports.Count) == Exports);
        Require(rows.All(row => row.Backend == RuntimeModuleBackend.Managed && row.ManagedAssemblies.Count > 0));
        foreach (var (module, function, arity) in Private)
            Require(!runtime.Modules.HasExport(module, function, arity));
        runtime.AssertManagedOnly();
    }

    private static async Task VerifyProjection()
    {
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(M.Name_asn1ct_eval_ext)]),
            new RuntimeLibraryStartupOptions { ManagedOnly = true },
            CancellationToken.None
        );
        Require(runtime.LibrarySelection.Modules.Count == 1);
        await using var caller = new RuntimeNodeFoundationHostActor(runtime);
        await caller.InvokeAsync(async context =>
        {
            var source = new Dictionary<Term, Term>
            {
                [A(Direct)] = I(17),
                [A(Indirect)] = A(NoValue)
            };
            for (int index = 0; index < MapKeys; index++)
                source[I(index)] = index % 2 == 0 ? I(index) : A(NoValue);
            var original = new MapTerm(source);
            var projected = new MapTerm(source.Where(row => !row.Value.Equals(A(NoValue))));
            var result = await Call(
                context,
                M.Name_asn1ct_eval_ext,
                ConvertMap,
                original
            );
            Require(result.Equals(projected));
            Require(original.Entries.Count == MapKeys + 2);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task VerifyMask(ProcessContext context)
    {
        var mask = new Integer((System.Numerics.BigInteger.One << Bits) - 1);
        var interval = Tuple(I(0), mask);

        ValueTask<Term> Check(Term value) => Call(
            context,
            M.Name_beam_bounds,
            Mask,
            interval,
            value
        );
        Require((await Check(mask)).Equals(A(True)));
        Require((await Check(new Integer(System.Numerics.BigInteger.One << Bits))).Equals(A(False)));
        Require((await Check(new FloatTerm(7))).Equals(A(False)));
        Require((await Check(Nil.Value)).Equals(A(False)));
    }

    private static async Task VerifyRanges(ProcessContext context)
    {
        var interval = Tuple(I(-2), I(5));
        var zero = Tuple(I(0), I(0));

        ValueTask<Term> Check(string op, Term other) => Call(
            context,
            M.Name_beam_bounds,
            RangeFunction,
            A(op),
            interval,
            other
        );
        Require((await Check(Divide, zero)).Equals(A(AnyRange)));
        Require((await Check(AddRanges, interval)).Equals(Tuple(I(-4), I(10))));
    }

    private static async Task VerifyDepth(ProcessContext context)
    {
        var empty = Nil.Value;
        Term tree = Tuple(A(CoreVariable), empty, A(Variable));
        var literal = Tuple(A(CoreLiteral), empty, I(0));
        for (int index = 0; index < Depth; index++)
            tree = Tuple(
                A(CoreCons),
                empty,
                tree,
                literal
            );
        var found = await Call(
            context,
            M.Name_core_lib,
            IsUsed,
            A(Variable),
            tree
        );
        Require(found.Equals(A(True)));
    }

    private static async Task VerifyShadowing(ProcessContext context)
    {
        var empty = Nil.Value;
        var x = Tuple(A(CoreVariable), empty, A(Variable));
        var y = Tuple(A(CoreVariable), empty, A(Other));
        var expression = Tuple(A(CoreTuple), empty, List(x, I(42)));

        ValueTask<Term> Used(Term bound) => Call(
            context,
            M.Name_core_lib,
            IsUsed,
            A(Variable),
            Tuple(
                A(CoreFunction),
                empty,
                List(bound),
                expression
            )
        );
        Require((await Used(x)).Equals(A(False)));
        Require((await Used(y)).Equals(A(True)));
    }

    private static async Task VerifyRewrite(ProcessContext context)
    {
        Term source = Nil.Value;
        for (int index = 0; index < Depth; index++)
            source = new Cons(I(index), source);
        var result = await Call(
            context,
            M.Name_eunit_autoexport,
            Transform,
            source,
            Nil.Value
        );
        Require(Cons.Items(result).SequenceEqual(Cons.Items(source)));
    }

    private static async Task VerifyStrip(ProcessContext context)
    {
        Term Form(string name, int arity) => Tuple(
            A(Function),
            I(2),
            A(name),
            I(arity),
            Nil.Value
        );
        var keep = Form(TestFunction, 0);
        var exported = Tuple(
            A(AttributeTag),
            I(1),
            A(Export),
            List(Tuple(A(TestFunction), I(0)))
        );
        var source = List(
            keep,
            Form(PrivateTest, 0),
            Form(Wrapper, 1),
            exported
        );
        var result = await Call(
            context,
            M.Name_eunit_striptests,
            Transform,
            source,
            Nil.Value
        );
        Require(result.Equals(List(keep, exported)));
    }

    private static async Task VerifyGraph(ProcessContext context)
    {
        ValueTask<Term> Action(string name, params Term[] args) => Call(
            context,
            M.Name_reltool_fgraph,
            name,
            args
        );
        var first = I(1);
        var second = new FloatTerm(1);
        var graph = await Action(
            GraphAdd,
            first,
            I(3),
            Nil.Value
        );
        graph = await Action(
            GraphAdd,
            second,
            I(4),
            graph
        );
        Require((await Action(GraphGet, first, graph)).Equals(I(3)));
        Require((await Action(GraphGet, second, graph)).Equals(I(4)));
        graph = await Action(GraphDelete, first, graph);
        Require(graph.Equals(List(second)));
        Require((await Action(GraphIncludes, first, graph)).Equals(A(False)));
        Require((await Action(GraphIncludes, second, graph)).Equals(A(True)));
    }

    private static async Task VerifyExpansion(ProcessContext context)
    {
        var empty = Nil.Value;
        var function = Tuple(A(CoreVariable), empty, A(Variable));
        var list = Tuple(A(CoreLiteral), empty, List(I(4)));
        var call = Tuple(
            A(CoreCall),
            List(I(17)),
            A(Lists),
            A(MapList),
            empty
        );
        var result = await Call(
            context,
            M.Name_sys_core_fold_lists,
            Expand,
            call,
            A(Lists),
            A(MapList),
            List(function, list)
        );
        Require(result is TupleTerm { Items: [Atom { Name: CoreLet }, Nil, _, var values, TupleTerm { Items: [Atom { Name: CoreLetRec }, ..] }] }
            && values.Equals(Tuple(A(CoreValues), empty, List(function, list))));
    }

    private static async Task VerifyListener(ProcessContext context)
    {
        var ip = Tuple(
            I(127),
            I(0),
            I(0),
            I(1)
        );
        var port = I(ListenerPort);
        var undefined = A(ServerOtpTestNames.Undefined);

        ValueTask<Term> Action(string name, params Term[] args) => Call(
            context,
            M.Name_dtls_listener_sup,
            name,
            args
        );
        Require((await Action(Lookup, ip, port)).Equals(undefined));
        await Action(G.Init, Nil.Value);
        var open = Tuple(undefined, context.Self);
        Require((await Action(
            RegisterListener,
            open,
            ip,
            port
        )).Equals(A(True)));
        Require((await Action(Lookup, ip, new FloatTerm(ListenerPort))).Equals(undefined));
        Require((await Action(Lookup, ip, port)).Equals(Tuple(A(G.Ok), context.Self)));
        var worker = context.Runtime.Spawn(_ => ValueTask.FromResult<Term>(Nil.Value));
        await worker.Completion.WaitAsync(G.Deadline);
        Require((await Action(
            RegisterListener,
            Tuple(undefined, worker.Pid),
            ip,
            port
        )).Equals(A(True)));
        Require((await Action(Lookup, ip, port)).Equals(undefined));
        Require((await Action(Lookup, ip, port)).Equals(undefined));
    }

    private static async Task VerifyDocument(ProcessContext context)
    {
        var empty = Nil.Value;
        string module = M.Name_xmerl_sax_simple_dom;

        Term Start(string name) => Tuple(
            A(StartElement),
            empty,
            String(name),
            Tuple(empty, String(name)),
            empty
        );

        Term End(string name) => Tuple(
            A(EndElement),
            empty,
            String(name),
            Tuple(empty, String(name))
        );
        var before = String(First);
        var after = String(Last);
        Term[] events =
        [
            A(StartDocument), Start(Outer), Tuple(A(Characters), before),
            Start(Inner), End(Inner), Tuple(A(Characters), after), End(Outer), A(EndDocument)
        ];
        var state = await Call(context, module, Initial);
        foreach (var item in events)
            state = await Call(
                context,
                module,
                Event,
                item,
                I(1),
                state
            );
        var dom = await Call(
            context,
            module,
            Dom,
            state
        );
        var inner = Tuple(A(Inner), empty, empty);
        Require(dom.Equals(List(Tuple(A(Outer), empty, List(before, inner, after)))));
    }
}
