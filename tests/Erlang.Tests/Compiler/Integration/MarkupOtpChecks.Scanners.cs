using M = Erlang.DirectOtpModuleNames;
using S = Erlang.Tests.ServiceOtpTestNames;
using static Erlang.Tests.MarkupOtpTestNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static partial class MarkupOtpChecks
{
    private static Term Token(string name, Term? value = null) => Tuple(A(name), I(TokenLine), value ?? A(name));

    private static Term Named(string text) => Token(NameToken, Tuple(A(text), Nil.Value, String(text)));

    private static async Task VerifyTokens(ProcessContext context)
    {
        var tokens = await Call(
            context,
            M.Name_xmerl_xpath_scan,
            ScannerTokens,
            String("a[@b='x']")
        );
        Require(tokens.Equals(List(
            Named(First),
            Token(Open),
            Token(AxisToken, A(AttributeAxis)),
            Token(Qualifier),
            Named(Second),
            Token(Assignment),
            Token(LiteralToken, String("x")),
            Token(Close),
            Token(EndToken)
        )));
        var invalid = await FailureTrace(
            Call(
                context,
                M.Name_xmerl_xpath_scan,
                ScannerTokens,
                String("unknown::bad")
            ),
            A(ErlangErrorReasons.FunctionClause)
        );
        var args = List(Nil.Value, String("unknown"), String("::bad"));
        Require(invalid is Cons head && head.Head.Equals(Frame(
            M.Name_xmerl_xpath_scan,
            ScannerAxis,
            args,
            AxisLine
        )));
    }

    private static async Task VerifyNumbers(ProcessContext context)
    {
        var number = await Call(
            context,
            M.Name_xmerl_xpath_scan,
            ScannerNumber,
            String(".125xyz")
        );
        Require(number.Equals(Tuple(Token(NumberToken, new FloatTerm(0.125)), String("xyz"))));
        var invalid = await FailureTrace(
            Call(
                context,
                M.Name_xmerl_xpath_scan,
                ScannerNumber,
                String("1.")
            ),
            A(ErlangErrorReasons.BadArgument)
        );
        Require(invalid is Cons { Head: TupleTerm { Items: [Atom { Name: ErlangModule }, Atom { Name: FloatParser }, _, _] } });
    }

    private static ValueTask<Term> Address(ProcessContext context, Term input) => Call(
        context,
        M.Name_xmerl_uri,
        Parse,
        input
    );

    private static async Task VerifyAddresses(ProcessContext context)
    {
        var host = String("example.test");
        var secure = await Address(context, String("https://example.test/a%20b?name=x"));
        Require(secure.Equals(Tuple(
            A(Https),
            host,
            I(DefaultHttpsPort),
            String("/a%20b"),
            String("?name=x")
        )));
        var escaped = await Address(context, String("http://a/\0\u0001 \u001f"));
        Require(escaped.Equals(Tuple(
            A(Http),
            String(First),
            I(DefaultHttpPort),
            String("/%00%01%20%1f"),
            Nil.Value
        )));
        var ftp = await Address(context, String("ftp://a:b@example.test/"));
        Require(ftp.Equals(Tuple(
            A(Ftp),
            Tuple(String(First), String(Second)),
            host,
            I(DefaultFtpPort),
            String("/")
        )));
        var sip = await Address(context, String("sip:a@example.test"));
        Require(sip.Equals(Tuple(
            A(Sip),
            String(First),
            A(None),
            host,
            I(DefaultSipPort),
            Nil.Value,
            Nil.Value
        )));
        var sms = await Address(context, String("sms:1,2?body=a"));
        Require(sms.Equals(Tuple(A(Sms), String("1,2?body=a"))));
    }

    private static async Task VerifyBadSegment(ProcessContext context)
    {
        var invalid = new FloatTerm(32.5);
        var input = Cons.From(Cons.Items(String("http://a/")).Append(invalid));
        var trace = await FailureTrace(Address(context, input), A(ErlangErrorReasons.BadArgument));
        if (trace is not Cons { Head: TupleTerm { Items: [Atom { Name: M.Name_xmerl_uri }, Atom { Name: DecimalToHex }, Integer arity, var location] } })
            throw new InvalidOperationException(Failure);
        var details = new MapTerm(new Dictionary<Term, Term>
        {
            [A(BitCause)] = Tuple(
                I(1),
                A(IntegerKind),
                A(BitType),
                invalid
            ),
            [A(Module)] = A(ErrorLibrary),
            [A(Function)] = A(Formatter)
        });
        Require(arity.Value == 1);
        Require(location.Equals(List(
            Tuple(A(ErlangSourceLocationNames.File), String(M.Name_xmerl_uri + Extension)),
            Tuple(A(ErlangSourceLocationNames.Line), I(DecimalLine)),
            Tuple(A(Info), details)
        )));
    }
}
