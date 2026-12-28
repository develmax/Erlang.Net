using M = Erlang.DirectOtpModuleNames;
using C = Erlang.Tests.ControlOtpTestNames;
using S = Erlang.Tests.ServiceOtpTestNames;
using static Erlang.Tests.DataOtpTestNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static partial class DataOtpChecks
{
    private static async Task VerifySurrogates(ProcessContext context)
    {
        var big = await Call(context, ToUtf16Be, I(GrinningFace));
        var small = await Call(context, ToUtf16Le, I(GrinningFace));
        Require(big.Equals(Codes(
            0xD8,
            0x3D,
            0xDE,
            0
        )));
        Require(small.Equals(Codes(
            0x3D,
            0xD8,
            0,
            0xDE
        )));
        Require((await Call(context, FromUtf16Be, big)).Equals(Codes(GrinningFace)));
        Require((await Call(context, FromUtf16Le, small)).Equals(Codes(GrinningFace)));
        Require((await Call(context, ToUtf16Be, I(OutsideUnicode))).Equals(Codes(0xFF, 0xFD)));
        Require((await Call(context, ToUtf16Le, I(OutsideUnicode))).Equals(Codes(0xFD, 0xFF)));
    }

    private static async Task VerifyTruncated(ProcessContext context)
    {
        var registry = context.Runtime.Modules;
        var table = await registry.Call(
            context,
            M.Name_logger_config,
            C.New,
            A(S.Table)
        );
        try
        {
            var threshold = new MapTerm(new Dictionary<Term, Term> { [A(S.Level)] = A(S.Emergency) });
            Term result = await registry.Call(
                context,
                M.Name_logger_config,
                S.Set,
                table,
                A(S.Primary),
                threshold
            );
            Require(result.Equals(A(GenContractNames.Ok)));
        }
        finally
        {
            await registry.Call(
                context,
                C.Ets,
                C.Delete,
                table
            );
        }
        var pair = await Call(context, FromUtf16Be, new BitString([0xD8, 0]));
        var narrow = await Call(context, FromUcs2Le, new BitString([0]));
        var wide = await Call(context, FromUcs4Be, new BitString([0, 0, 0, 65, 0]));
        Require(pair.Equals(Tuple(A(ErlangExceptionClasses.Error), A(InvalidUtf16))));
        Require(narrow.Equals(Tuple(A(ErlangExceptionClasses.Error), A(InvalidUcs2))));
        Require(wide.Equals(Tuple(A(ErlangExceptionClasses.Error), A(InvalidUcs4))));
    }

    private static async Task VerifyMissingConfig(ProcessContext context)
    {
        var problem = await Fails(
            context,
            FromUcs2Le,
            new BitString([1]),
            ErlangExceptionClasses.Error,
            A(ErlangErrorReasons.UndefinedFunction)
        );
        Require(problem.StackTraceTerm is Cons
        {
            Head: TupleTerm { Items: [Atom { Name: M.Name_logger_config }, Atom { Name: S.Allow }, _, _] }
        });
    }

    private static async Task VerifyUtf8(ProcessContext context)
    {
        var reason = Tuple(A(Ucs), Tuple(A(BadUtf)));
        byte[][] malformed =
        [
            [0x80],
            [0xC0, 0x80],
            [0xE0, 0x80, 0x80],
            [0xF0, 0x90, 0x80]
        ];
        foreach (var bytes in malformed)
            await Fails(
                context,
                FromUtf8,
                new BitString(bytes),
                ErlangExceptionClasses.Exit,
                reason
            );
        // This release accepts a three-byte surrogate in this API.
        Require((await Call(context, FromUtf8, new BitString([0xED, 0xA0, 0x80]))).Equals(Codes(FirstSurrogate)));
        Require((await Call(context, FromUtf8, new BitString([0xF0, 0x9F, 0x98, 0x80]))).Equals(Codes(GrinningFace)));
    }

    private static async Task VerifyLatin(ProcessContext context)
    {
        var original = new BitString([0xA4, 0xA6, 0xA8, 0xB4, 0xB8, 0xBC, 0xBD, 0xBE]);
        var converted = await Call(context, FromLatin9, original);
        var expected = Codes(
            0x20AC,
            0x160,
            0x161,
            0x17D,
            0x17E,
            0x152,
            0x153,
            0x178
        );
        Require(converted.Equals(expected));
        await Fails(
            context,
            FromLatin9,
            new Cons(I(65), A(Marker)),
            ErlangExceptionClasses.Error,
            Tuple(A(ErlangErrorReasons.BadGenerator), A(Marker))
        );
    }

    private static async Task VerifyAliases(ProcessContext context)
    {
        var result = await Call(
            context,
            ToUnicode,
            Codes(0xA4),
            A(LatinAlias)
        );
        Require(result.Equals(Codes(0x20AC)));
        var ascii = await Call(
            context,
            IsInCharset,
            Codes(65, 0xA4),
            A(AsciiAlias)
        );
        Require(ascii.Equals(A(False)));
        try
        {
            await Call(
                context,
                ToUnicode,
                I(65),
                A(Unknown)
            );
            throw new InvalidOperationException(Failure);
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == ErlangExceptionClasses.Exit);
            Require(error.Reason.Equals(Tuple(A(BadCode), I(65), A(Unknown))));
        }
    }

    private static async Task VerifyNested(ProcessContext context)
    {
        var input = Term.List(I(65), Term.List(I(GrinningFace)));
        var encoded = await Call(context, ToUtf8, input);
        var bytes = Codes(
            65,
            0xF0,
            0x9F,
            0x98,
            0x80
        );
        Require(encoded.Equals(bytes));
        var problem = await Fails(
            context,
            ToUtf8,
            new Cons(I(65), A(Marker)),
            ErlangExceptionClasses.Error,
            A(ErlangErrorReasons.FunctionClause)
        );
        Require(problem.StackTraceTerm is Cons
        {
            Head: TupleTerm { Items: [Atom { Name: Lists }, Atom { Name: FlatMap }, Cons { Head: FunctionTerm { Arity: 1 } }, _] }
        });
    }
}
