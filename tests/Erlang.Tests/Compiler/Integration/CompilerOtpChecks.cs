using M = Erlang.DirectOtpModuleNames;
using static Erlang.Tests.CompilerOtpTestNames;
using static Erlang.Term;

namespace Erlang.Tests;

internal static partial class CompilerOtpChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Owners, VerifyOwners);
        RegisterCallTypes(test);
        RegisterUtilities(test);
        test(Width, () => Run(VerifyWidth));
        test(Choice, () => Run(VerifyChoice));
        test(Nesting, () => Run(VerifyIndent));
        test(LongText, () => Run(VerifyDepth));
        test(Errors, () => Run(VerifyFailures));
        test(Persistence, () => Run(VerifyPersistence));
        test(Acyclic, () => Run(VerifyAcyclic));
        test(Connectivity, () => Run(VerifyConnectivity));
        test(Bidirectional, () => Run(VerifyShortestPath));
        test(NumericKeys, () => Run(VerifyNumericKeys));
        test(GraphFold, () => Run(VerifyFold));
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create()
    {
        string[] selected = [.. M.Compiler, M.Name_beam_bounds, M.Name_erl_bifs];
        var options = selected.Select(name => RuntimeModuleSelection.Managed(name, M.Required(name))).ToList();
        var dependencies = options.SelectMany(item => item.Dependencies).ToHashSet(StringComparer.Ordinal);
        dependencies.ExceptWith(selected);
        if (dependencies.Remove(SofsNames.Module))
        {
            options.Add(RuntimeModuleSelection.Managed(SofsNames.Module, [DigraphLibraryNames.Graph]));
            options.Add(RuntimeModuleSelection.Managed(DigraphLibraryNames.Graph, DigraphLibraryNames.GraphDependencies));
            dependencies.UnionWith(DigraphLibraryNames.GraphDependencies);
        }
        if (dependencies.Remove(RandLibraryNames.Module))
        {
            options.Add(RuntimeModuleSelection.Managed(RandLibraryNames.Module, RandLibraryNames.Required));
            dependencies.UnionWith(RandLibraryNames.Required);
        }
        if (dependencies.Remove(StringFloatNativeNames.Module))
        {
            dependencies.Remove(UnicodeNativeNames.Module);
            dependencies.Add(LibrarySelectionNames.UnicodeUtilityModule);
            options.Add(RuntimeModuleSelection.Managed(StringFloatNativeNames.Module, LibrarySelectionNames.StringDependencies));
            options.Add(RuntimeModuleSelection.Managed(UnicodeNativeNames.Module, LibrarySelectionNames.UnicodeDependencies));
        }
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
        Require(M.Compiler.Length == Count);
        int refused = 0;
        foreach (string module in M.Compiler)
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
        var rows = runtime.LibrarySelection.Modules.Where(row => M.Compiler.Contains(row.Module, StringComparer.Ordinal)).ToArray();
        Require(rows.Length == Count && rows.Sum(row => row.Exports.Count) == Exports);
        Require(rows.All(row => row.Backend == RuntimeModuleBackend.Managed && row.ManagedAssemblies.Count > 0));
        foreach (var (module, function, arity) in Private)
            Require(!runtime.Modules.HasExport(module, function, arity));
        runtime.AssertManagedOnly();
    }

    private static ValueTask<Term> Pretty(ProcessContext context, string function, params Term[] arguments)
        => Call(
            context,
            M.Name_prettypr,
            function,
            arguments
        );

    private static async Task VerifyWidth(ProcessContext context)
    {
        var tab = await Pretty(context, DocumentText, Term.String(Tab));
        var mark = await Pretty(context, NullText, Term.String(Markup));
        Require(tab.Equals(Tuple(A(DocumentText), new Cons(I(TabWidth), Term.String(Tab)))));
        Require(mark.Equals(Tuple(A(DocumentText), new Cons(I(0), Term.String(Markup)))));
        var combined = await Pretty(
            context,
            Beside,
            mark,
            tab
        );
        Require((await Pretty(context, Format, combined)).Equals(Term.String(Both)));
    }

    private static async Task VerifyChoice(ProcessContext context)
    {
        var left = await Pretty(context, DocumentText, Term.String(Hello));
        var right = await Pretty(context, DocumentText, Term.String(World));
        var choice = await Pretty(context, Sep, List(left, right));
        var width = I(Spaces.Length);
        var shortLine = I(Spaces.Length - 1);
        var flat = await Pretty(
            context,
            Format,
            choice,
            width,
            width
        );
        var page = await Pretty(
            context,
            Format,
            choice,
            shortLine,
            width
        );
        var ribbon = await Pretty(
            context,
            Format,
            choice,
            width,
            shortLine
        );
        Require(flat.Equals(Term.String(Spaces)));
        Require(page.Equals(Term.String(Newlines)) && ribbon.Equals(page));
    }

    private static async Task VerifyIndent(ProcessContext context)
    {
        var first = await Pretty(context, DocumentText, Term.String(Hello));
        var last = await Pretty(context, DocumentText, Term.String(World));
        var forced = await Pretty(context, Break, last);
        var nested = await Pretty(
            context,
            Nest,
            I(2),
            forced
        );
        var document = await Pretty(
            context,
            Above,
            first,
            nested
        );
        Require((await Pretty(context, Format, document)).Equals(Term.String(Indented)));
    }

    private static async Task VerifyDepth(ProcessContext context)
    {
        Term word = Term.String(new string(Hello[0], Depth));
        var document = await Pretty(context, DocumentText, word);
        Require((await Pretty(context, Format, document)).Equals(word));
    }

    private static async Task VerifyFailures(ProcessContext context)
    {
        async Task FailureOn(string value, string kind, string reason)
        {
            try
            {
                await Pretty(context, Format, A(value));
                throw new InvalidOperationException(Failure);
            }
            catch (ErlangException error)
            {
                Require(error.ExceptionClass == kind && error.Reason.Equals(A(reason)));
                Require(error.StackTraceTerm is Cons);
            }
        }

        await FailureOn(Invalid, ErlangExceptionClasses.Error, ErlangErrorReasons.FunctionClause);
        await FailureOn(Absent, ErlangExceptionClasses.Throw, NoLayout);
    }
}
