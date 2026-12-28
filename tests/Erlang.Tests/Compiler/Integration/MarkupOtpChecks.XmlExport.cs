using M = Erlang.DirectOtpModuleNames;
using E = Erlang.Tests.ControlOtpTestNames;
using X = Erlang.Tests.XmlExportOtpTestNames;
using static Erlang.Tests.MarkupOtpTestNames;
using static Erlang.Term;

namespace Erlang.Tests;

internal static partial class MarkupOtpChecks
{
    private static void RegisterXmlExport(Action<string, Func<Task>> test)
    {
        test(X.Inheritance, () => Run(VerifyXmlInheritance));
        test(X.ExplicitOnly, VerifyMissingRenderer);
        test(X.Nested, () => Run(VerifyXmlIolist));
        test(X.Unhandled, () => Run(VerifyUnknownTag));
        test(X.Processing, () => Run(VerifyInstruction));
        test(X.Cycle, () => Run(VerifyXmlCycle));
        test(X.Forward, () => Run(VerifyXmlForward));
        test(X.Root, () => Run(VerifyValidationRoot));
        test(X.MutableRules, () => Run(VerifyXmlRules));
        test(X.Stack, () => Run(VerifyCaughtValidation));
    }

    private static ValueTask<Term> Export(ProcessContext context, string operation, params Term[] args)
        => Call(
            context,
            Dispatcher,
            operation,
            args
        );

    private static async Task VerifyXmlInheritance(ProcessContext context)
    {
        var sgml = A(M.Name_xmerl_otpsgml);
        Require((await Export(context, X.Callbacks, sgml)).Equals(List(sgml, A(M.Name_xmerl_sgml))));
        var xml = A(M.Name_xmerl_xml);
        var html = A(M.Name_xmerl_html);
        var first = await Export(
            context,
            X.SimpleElement,
            A(Break),
            List(html, xml)
        );
        var last = await Export(
            context,
            X.SimpleElement,
            A(Break),
            List(xml, html)
        );
        Require(first.Equals(List(List(String("<"), String(Break), String(">")), Nil.Value)));
        Require(last.Equals(List(String("<"), String(Break), String("/>"))));
    }

    private static async Task VerifyMissingRenderer()
    {
        await using var runtime = await Create([.. M.Data.Where(owner => owner != M.Name_xmerl_html), M.Name_logger_config]);
        Require(!runtime.Modules.IsModuleLoaded(M.Name_xmerl_html));
        await using var caller = new RuntimeNodeFoundationHostActor(runtime);
        await caller.InvokeAsync(async context =>
        {
            var missing = A(M.Name_xmerl_html);
            var trace = await FailureTrace(Export(context, X.Callbacks, missing), A(ErlangErrorReasons.UndefinedFunction));
            Require(trace.Equals(List(
                Tuple(
                    missing,
                    A(X.Inherit),
                    Nil.Value,
                    Nil.Value
                ),
                Frame(
                    Dispatcher,
                    X.Check,
                    I(2),
                    X.CheckLine
                ),
                Frame(
                    Dispatcher,
                    X.Callbacks,
                    I(1),
                    X.CallbackLine
                )
            )));
            var result = await Export(
                context,
                X.SimpleElement,
                A(Break),
                List(missing, A(M.Name_xmerl_xml))
            );
            Require(result.Equals(List(String("<"), String(Break), String("/>"))));

            return true;
        });
        Require(!runtime.Modules.IsModuleLoaded(M.Name_xmerl_html));
        runtime.AssertManagedOnly();
    }

    private static async Task VerifyXmlIolist(ProcessContext context)
    {
        var element = Tuple(A(Item), List(String("a<&"), A(Leaf)));
        var expected = List(
            List(String("<"), String(Item), String(">")),
            List(String("a&lt;&amp;"), List(String("<"), String(Leaf), String("/>"))),
            List(String("</"), String(Item), String(">"))
        );
        var simple = await Export(
            context,
            X.SimpleElement,
            element,
            A(M.Name_xmerl_xml)
        );
        var expanded = await Library(context, ExpandElement, element);
        var normal = await Export(
            context,
            X.ExportElement,
            expanded,
            A(M.Name_xmerl_xml)
        );
        Require(simple.Equals(expected) && normal.Equals(expected));
    }

    private static async Task VerifyUnknownTag(ProcessContext context)
    {
        var text = Tuple(
            A(XmlText),
            Nil.Value,
            I(1),
            Nil.Value,
            String(Value),
            A(X.Text)
        );
        var reason = Tuple(A(X.Unknown), Tuple(A(X.TextTag), List(String(Value))));
        await FailureTrace(Export(
            context,
            X.ExportElement,
            text,
            Nil.Value
        ), reason, ErlangExceptionClasses.Exit);
    }

    private static async Task VerifyInstruction(ProcessContext context)
    {
        var instruction = Tuple(
            A(X.Instruction),
            A(Item),
            Nil.Value,
            I(1),
            String(Value)
        );
        var xml = A(M.Name_xmerl_xml);
        Require(await Export(
            context,
            X.ExportElement,
            instruction,
            xml
        ) is Nil);
        var state = Tuple(A(Marker), List(I(1)));
        Require((await Export(
            context,
            X.ExportElement,
            instruction,
            xml,
            state
        )).Equals(state));
    }

    private static async Task VerifyXmlCycle(ProcessContext context)
    {
        var owner = A(X.CycleOwner);
        context.Runtime.Modules.Register(
            X.CycleOwner,
            X.Inherit,
            0,
            (_, _) => ValueTask.FromResult<Term>(List(owner))
        );
        var reason = Tuple(A(X.CycleReason), Tuple(owner, owner));
        await FailureTrace(Export(context, X.Callbacks, owner), reason, ErlangExceptionClasses.Exit);
    }

    private static async Task VerifyXmlForward(ProcessContext context)
    {
        var calls = new List<Term>();
        var modules = context.Runtime.Modules;
        modules.Register(
            X.Fixture,
            X.Inherit,
            0,
            (_, _) => ValueTask.FromResult<Term>(List(A(M.Name_xmerl_xml)))
        );
        modules.Register(
            X.Fixture,
            Item,
            X.TagArity,
            async (guest, args) =>
        {
            await guest.YieldExecution();
            calls.Add(args[3]);

            return Tuple(A(X.Alias), A(Leaf));
        }
        );
        modules.Register(
            X.Fixture,
            Leaf,
            X.TagArity,
            async (guest, args) =>
        {
            await guest.YieldExecution();
            calls.Add(args[3]);

            return Tuple(A(X.Redefine), List(A(Break)));
        }
        );
        var element = await Library(context, ExpandElement, A(Item));
        var output = await Export(
            context,
            X.ExportElement,
            element,
            A(X.Fixture)
        );
        Require(calls.Count == 2 && calls.All(item => item.Equals(element)));
        Require(output.Equals(List(List(String("<"), String(Break), String("/>")))));
    }

    private static ValueTask<Term> Validate(ProcessContext context, Term scanner, Term document)
        => Call(
            context,
            M.Name_xmerl_validate,
            X.Validator,
            scanner,
            document
        );

    private static Term Scanner(string root, Term rules)
    {
        var fields = Enumerable.Repeat<Term>(A(X.Undefined), X.ScannerSize).ToArray();
        fields[0] = A(X.Scanner);
        fields[X.StandaloneField - 1] = A(X.StandaloneNo);
        fields[X.RootField - 1] = A(root);
        fields[X.DtdField - 1] = A(X.Internal);
        fields[X.RulesField - 1] = rules;

        return Tuple(fields);
    }

    private static async Task VerifyValidationRoot(ProcessContext context)
    {
        var element = await Library(context, ExpandElement, A(Item));
        var mismatch = await Validate(context, Scanner(Parent, Nil.Value), element);
        Require(mismatch.Equals(Tuple(A(ErlangExceptionClasses.Error), Tuple(A(X.Mismatch), A(Item), A(Parent)))));
        var invalid = await Validate(context, A(Invalid), element);
        Require(invalid.Equals(Tuple(A(ErlangExceptionClasses.Error), Tuple(A(X.NotElement), element))));
    }

    private static async Task<Term> RuleTable(ProcessContext context)
    {
        var table = A(X.RuleTable);
        var created = await Call(
            context,
            E.Ets,
            E.New,
            table,
            List(A(E.Named))
        );
        Require(created.Equals(table));

        return table;
    }

    private static async Task VerifyXmlRules(ProcessContext context)
    {
        var table = await RuleTable(context);
        var scanner = Scanner(Item, table);
        var element = (TupleTerm)await Library(context, ExpandElement, A(Item));
        var missing = await Validate(context, scanner, element);
        Require(missing.Equals(Tuple(A(ErlangExceptionClasses.Error), Tuple(A(X.UnknownElement), A(Item)))));
        var rule = element.Items.ToArray();
        rule[X.ContentField - 1] = A(X.Empty);
        await Call(
            context,
            E.Ets,
            E.Insert,
            table,
            Tuple(Tuple(A(X.Definition), A(Item)), Tuple(rule))
        );
        var validated = await Validate(context, scanner, element);
        Require(validated.Equals(element));
    }

    private static async Task VerifyCaughtValidation(ProcessContext context)
    {
        var table = await RuleTable(context);
        var element = await Library(context, ExpandElement, A(Item));
        await Call(
            context,
            E.Ets,
            E.Insert,
            table,
            Tuple(Tuple(A(X.Definition), A(Item)), A(Invalid))
        );
        var result = await Validate(context, Scanner(Item, table), element);
        var frames = List(
            Frame(
                M.Name_xmerl_validate,
                X.Document,
                I(4),
                X.DocumentLine
            ),
            Frame(
                M.Name_xmerl_validate,
                X.Validator,
                I(2),
                X.ValidationLine
            )
        );
        var reason = Tuple(A(X.RecordError), A(Invalid));
        Require(result.Equals(Tuple(A(X.Exit), Tuple(reason, frames))));
    }
}
