using M = Erlang.DirectOtpModuleNames;
using S = Erlang.Tests.ServiceOtpTestNames;
using static Erlang.Tests.MarkupOtpTestNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static partial class MarkupOtpChecks
{
    private static async Task VerifyElements(ProcessContext context)
    {
        var attrs = List(Tuple(A(Key), I(42)));
        var compact = Tuple(A(Item), attrs, List(String("Hi"), A(Leaf)));
        var expanded = await Library(context, ExpandElement, compact);
        if (expanded is not TupleTerm { Items: [Atom { Name: XmlElement }, Atom { Name: Item }, _, _, _, Nil, Integer pos, var attributes, var content, ..] }
            || attributes is not Cons { Head: TupleTerm { Items: [Atom { Name: XmlAttribute }, Atom { Name: Key }, _, _, _, var parent, _, _, var value, _] }, Tail: Nil }
            || Cons.Items(content).ToArray() is not [TupleTerm text, TupleTerm leaf])
            throw new InvalidOperationException(Failure);
        Require(pos.Value == 1 && parent.Equals(List(Tuple(A(Item), I(1)))) && value.Equals(String("42")));
        Require(text.Items[0].Equals(A(XmlText)) && text.Items[1].Equals(parent));
        Require(leaf.Items[1].Equals(A(Leaf)) && leaf.Items[5].Equals(parent) && leaf.Items[6].Equals(I(2)));
        Require((await Library(
            context,
            FindAttribute,
            A(Key),
            attributes
        )).Equals(Tuple(A(Value), value)));
        var simple = await Library(context, SimplifyElement, expanded);
        Require(simple.Equals(Tuple(A(Item), List(Tuple(A(Key), String("42"))), List(String("Hi"), Tuple(A(Leaf), Nil.Value, Nil.Value)))));
        var nested = Tuple(A(Item), List(List(new BitString("x"u8.ToArray()), String("yz"))));
        var normalized = await Library(context, NormalizeElement, nested);
        Require((await Library(context, SimplifyElement, normalized)).Equals(Tuple(A(Item), Nil.Value, List(String("xyz")))));
    }

    private static async Task VerifyCharset(ProcessContext context)
    {
        var auto = Tuple(A(Auto), A(Iso), String("A"));
        var big = List(
            I(254),
            I(255),
            I(0),
            I(65)
        );
        var utf = List(
            I(239),
            I(187),
            I(191),
            I(65)
        );
        Require((await Library(context, DetectCharset, big)).Equals(auto));
        Require((await Library(context, DetectCharset, utf)).Equals(auto));
        var broken = List(
            I(239),
            I(187),
            I(191),
            I(255)
        );
        var trace = await FailureTrace(
            Library(context, DetectCharset, broken),
            Tuple(A(DataOtpTestNames.Ucs), Tuple(A(DataOtpTestNames.BadUtf))),
            ErlangExceptionClasses.Exit
        );
        Require(Cons.Items(trace).ToArray() is
        [
            TupleTerm { Items: [Atom { Name: M.Name_xmerl_ucs }, Atom { Name: DataOtpTestNames.FromUtf8 }, _, _] },
            TupleTerm { Items: [Atom { Name: M.Name_xmerl_lib }, Atom { Name: AutoDetect }, _, _] },
            TupleTerm { Items: [Atom { Name: M.Name_xmerl_lib }, Atom { Name: DetectCharset }, _, _] }
        ]);
    }

    private static async Task VerifyClasses(ProcessContext context)
    {
        Require((await Library(context, IsChar, I(FirstInvalidSurrogate))).Equals(A(False)));
        Require((await Library(context, IsChar, I(FirstInvalidSurrogate - 1))).Equals(A(True)));
        Require((await Library(context, IsChar, new FloatTerm(65.0))).Equals(A(True)));
        Require((await Library(context, IsLetter, I(MaxLetter))).Equals(A(True)));
        Require((await Library(context, IsLetter, I(MaxLetter + 1))).Equals(A(False)));
        Require((await Library(context, IsNameCharacter, I(FirstCombining))).Equals(A(True)));
        Require((await Library(context, IsNcName, String("a:b"))).Equals(A(True)));
        Require((await Library(context, IsNcName, String(":x"))).Equals(A(False)));
        Require((await Library(context, IsName, String(":x"))).Equals(A(True)));
        var trace = await FailureTrace(Library(context, IsName, Nil.Value), A(ErlangErrorReasons.FunctionClause));
        Require(trace.Equals(List(Frame(
            M.Name_xmerl_lib,
            IsName,
            List(Nil.Value),
            NameLine
        ))));
    }

    private static async Task VerifySchema(ProcessContext context)
    {
        var qualified = Tuple(A(QualifiedType), Nil.Value, A(SchemaNamespace));
        var unknown = Tuple(A(QualifiedType), Nil.Value, A(Invalid));
        Require((await Library(context, IsBuiltin, qualified)).Equals(A(True)));
        Require((await Library(context, IsBuiltin, unknown)).Equals(A(False)));
        Require((await Library(context, IsXsdString, qualified)).Equals(A(False)));
        Require((await Library(context, IsXsdString, A(IdType))).Equals(A(True)));
        Require((await Library(context, IsFacet, A(MinLength))).Equals(A(True)));
        Require((await Library(context, IsFacet, String(MinLength))).Equals(A(False)));
    }

    private static async Task VerifyEscapes(ProcessContext context)
    {
        var nested = List(String("a"), List(I('&'), new BitString("<b>"u8.ToArray())));
        Require((await Library(context, ExportText, nested)).Equals(String("a&amp;&lt;b&gt;")));
        Require((await Library(context, ExportAttribute, String("<a&\"b>"))).Equals(String("&lt;a&amp;&quot;b>")));
        Require((await Library(context, ExportCdata, String("x>"))).Equals(String("<![CDATA[x>]]>")));
    }

    private static ValueTask<Term> RenderElement(
        ProcessContext context,
        string module,
        string tag,
        Term content,
        Term? attributes = null
    ) => Call(
        context,
        module,
        ElementTag,
        A(tag),
        content,
        attributes ?? Nil.Value,
        Nil.Value,
        A(Parent)
    );

    private static async Task VerifyRender(ProcessContext context)
    {
        var attrs = await Library(context, ExpandAttributes, List(Tuple(A(Key), I(42))));
        var attr = List(
            String(" "),
            String(Key),
            String("=\""),
            String("42"),
            String("\"")
        );
        var expected = List(List(
            String("<"),
            String(Item),
            List(attr),
            String(">")
        ), String("Hi"), List(String("</"), String(Item), String(">")));
        foreach (var renderer in new[] { M.Name_xmerl_xml, M.Name_xmerl_sgml })
            Require((await RenderElement(
                context,
                renderer,
                Item,
                String("Hi"),
                attrs
            )).Equals(expected));
        var br = await RenderElement(
            context,
            M.Name_xmerl_html,
            Break,
            Nil.Value
        );
        Require(br.Equals(List(List(String("<"), String(Break), String(">")), Nil.Value)));
        var paragraph = await Call(
            context,
            M.Name_xmerl_html,
            Paragraph,
            Nil.Value,
            Nil.Value,
            Nil.Value,
            A(Parent)
        );
        Require(paragraph.Equals(List(List(String("<"), String(Paragraph), String(">")), String(" "), List(String("</"), String(Paragraph), String(">")))));
        var strong = await RenderElement(
            context,
            M.Name_xmerl_otpsgml,
            Strong,
            String("s")
        );
        Require(strong.Equals(List(List(String("<"), String("em"), String(">")), String("s"), List(String("</"), String("em"), String(">")))));
        Require((await Call(
            context,
            M.Name_xmerl_sgml,
            CdataTag,
            String("x>")
        )).Equals(String("x&gt;")));
    }

    private static async Task VerifyIndentation(ProcessContext context)
    {
        var child = List(String("a"));
        var element = await RenderElement(
            context,
            M.Name_xmerl_xml_indent,
            Item,
            List(child)
        );
        var indented = List(List(
            I(10),
            I(32),
            I(32),
            String("a")
        ), I(10));
        Require(element.Equals(List(List(String("<"), String(Item), String(">")), indented, List(String("</"), String(Item), String(">")))));
        var helper = Frame(
            M.Name_xmerl_xml_indent,
            Projection,
            I(3),
            ProjectionLine
        );
        var caller = Frame(
            M.Name_xmerl_xml_indent,
            ElementTag,
            I(5),
            ProjectionLine
        );
        foreach (int count in new[] { 1, 2, 10 })
        {
            var malformed = Cons.From(Enumerable.Repeat(child, count), A(Invalid));
            var trace = await FailureTrace(
                RenderElement(
                    context,
                    M.Name_xmerl_xml_indent,
                    Item,
                    malformed
                ),
                Tuple(A(ErlangErrorReasons.BadGenerator), A(Invalid))
            );
            Require(trace.Equals(List(helper, helper, caller)));
        }
    }
}
