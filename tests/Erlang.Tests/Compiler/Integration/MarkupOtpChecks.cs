using M = Erlang.DirectOtpModuleNames;
using S = Erlang.Tests.ServiceOtpTestNames;
using static Erlang.Tests.MarkupOtpTestNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static partial class MarkupOtpChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Owners, VerifyOwners);
        test(Reachable, VerifyReachable);
        test(Elements, () => Run(VerifyElements));
        test(Charset, () => Run(VerifyCharset));
        test(Classes, () => Run(VerifyClasses));
        test(Schema, () => Run(VerifySchema));
        test(Escapes, () => Run(VerifyEscapes));
        test(Render, () => Run(VerifyRender));
        test(Indentation, () => Run(VerifyIndentation));
        test(Tokens, () => Run(VerifyTokens));
        test(Numbers, () => Run(VerifyNumbers));
        test(Addresses, () => Run(VerifyAddresses));
        test(BadSegment, () => Run(VerifyBadSegment));
        test(Streaming, () => Run(VerifyStreaming));
        test(Visitors, () => Run(VerifyVisitors));
        test(UpdatedTree, () => Run(VerifyUpdatedTree));
        test(CallFailures, () => Run(VerifyCallFailures));
        test(Lifetime, () => Run(VerifyLifetime));
        RegisterXmlExport(test);
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create(params string[] modules)
    {
        var options = modules.Select(name => RuntimeModuleSelection.Managed(name, M.Required(name))).ToList();
        var dependencies = options.SelectMany(item => item.Dependencies).ToHashSet(StringComparer.Ordinal);
        if (modules.Contains(M.Name_logger_config, StringComparer.Ordinal))
            dependencies.Add(S.Logger);
        dependencies.ExceptWith(modules);
        if (dependencies.Remove(Strings))
        {
            dependencies.Add(CharacterUtility);
            options.Add(RuntimeModuleSelection.Managed(Characters, [Lists, CharacterUtility]));
            options.Add(RuntimeModuleSelection.Managed(Strings, [ErlangModule, Lists, Characters, CharacterUtility]));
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
        await using var runtime = await Create([.. M.Data, M.Name_logger_config]);
        await using var caller = new RuntimeNodeFoundationHostActor(runtime);
        await caller.InvokeAsync(async context =>
        {
            await test(context);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static ValueTask<Term> Library(ProcessContext context, string operation, params Term[] arguments)
        => Call(
            context,
            M.Name_xmerl_lib,
            operation,
            arguments
        );

    private static ValueTask<Term> Call(
        ProcessContext context,
        string owner,
        string operation,
        params Term[] arguments
    ) => context.Runtime.Modules.Call(
        context,
        owner,
        operation,
        arguments
    );

    private static async Task<Term> FailureTrace(ValueTask<Term> invocation, Term reason, string kind = ErlangExceptionClasses.Error)
    {
        try
        {
            await invocation;
            throw new InvalidOperationException(Failure);
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == kind && error.Reason.Equals(reason));
            Require(error.StackTraceTerm is Cons);

            return error.StackTraceTerm;
        }
    }

    private static Term Frame(
        string owner,
        string operation,
        Term arity,
        int line
    ) => Tuple(
        A(owner),
        A(operation),
        arity,
        List(Tuple(A(ErlangSourceLocationNames.File), String(owner + Extension)), Tuple(A(ErlangSourceLocationNames.Line), I(line)))
    );

    private static async Task VerifyOwners()
    {
        Require(M.Data is
        [
            M.Name_io_lib_fread,
            M.Name_xmerl,
            M.Name_xmerl_html,
            M.Name_xmerl_lib,
            M.Name_xmerl_otpsgml,
            M.Name_xmerl_sgml,
            M.Name_xmerl_ucs,
            M.Name_xmerl_uri,
            M.Name_xmerl_validate,
            M.Name_xmerl_xml,
            M.Name_xmerl_xml_indent,
            M.Name_xmerl_xpath_scan
        ]);
        await using var runtime = await Create([.. M.Data, M.Name_logger_config]);
        int exported = 0;
        int refused = 0;
        foreach (string owner in M.Data)
        {
            var row = runtime.LibrarySelection.Modules.Single(entry => entry.Module == owner);
            Require(row.Backend == RuntimeModuleBackend.Managed && row.ManagedAssemblies.Count > 0);
            exported += row.Exports.Count;
            var dependencies = M.Required(owner);
            foreach (string omitted in dependencies)
            {
                try
                {
                    RuntimeModuleSelection.Managed(owner, dependencies.Where(name => name != omitted));
                    throw new InvalidOperationException(Failure);
                }
                catch (ArgumentException)
                {
                    refused++;
                }
            }
        }
        Require(exported == PublicEntries + FreadOtpTestNames.Exports + XmlExportOtpTestNames.Exports
            && refused == DependencyEdges + FreadOtpTestNames.Dependencies + XmlExportOtpTestNames.Dependencies
            && Private.Length == HiddenEntries && XmlExportOtpTestNames.Private.Length == XmlExportOtpTestNames.Hidden);
        foreach (var (owner, name, arity) in Private.Concat(XmlExportOtpTestNames.Private))
            Require(!runtime.Modules.HasExport(owner, name, arity));
        Require(runtime.Modules.IsModuleLoaded(Dispatcher));
        runtime.AssertManagedOnly();
    }

    private static async Task VerifyReachable()
    {
        await using var runtime = await Create(M.Name_xmerl_uri);
        var expected = M.Required(M.Name_xmerl_uri).Append(M.Name_xmerl_uri).ToHashSet(StringComparer.Ordinal);
        expected.Add(Characters);
        expected.Add(CharacterUtility);
        Require(expected.SetEquals(runtime.LibrarySelection.Modules.Select(module => module.Module)));
        Require(!runtime.Modules.IsModuleLoaded(Dispatcher));
        Require(!runtime.Modules.IsModuleLoaded(M.Name_xmerl_validate));
        Require(!runtime.Modules.IsModuleLoaded(M.Name_xmerl_lib));
        Require(!runtime.Modules.IsModuleLoaded(M.Name_xmerl_ucs));
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var value = await actor.InvokeAsync(async context => await Call(
            context,
            M.Name_xmerl_uri,
            Resolve,
            String("http://example.test/root"),
            String("leaf")
        ));
        Require(value.Equals(A(Ok)));
        runtime.AssertManagedOnly();
    }
}
