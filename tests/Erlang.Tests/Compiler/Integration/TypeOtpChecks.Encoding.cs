using M = Erlang.DirectOtpModuleNames;
using static Erlang.Tests.TypeOtpTestNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static partial class TypeOtpChecks
{
    private static async Task VerifyUnits(ProcessContext context)
    {
        var empty = new BitString([]);
        var expected = Tuple(A(BitType), I(MaximumUnit), A(True));
        Require((await Call(context, MakeType, empty)).Equals(expected));
        var value = new BitString([0xA0], 3);
        var three = await Call(context, MakeType, value);
        Require(three.Equals(Tuple(A(BitType), I(1), A(False))));
        var padded = new BitString([0xA0, 0x20, 0x30]);
        var bytes = await Call(context, MakeType, padded);
        Require(bytes.Equals(Tuple(A(BitType), I(8), A(False))));
        Require((await Call(context, Encode, expected)).Equals(new BitString([0x80, 2, 0xFF])));
    }

    private static async Task VerifyRange(ProcessContext context)
    {
        long edge = 1L << WordBits;
        var interval = Range(I(-edge), I(edge - 1));
        var encoded = await Call(context, Encode, interval);
        byte[] bounds = [
            0x60, 0x20, 0xF8, 0, 0, 0, 0, 0, 0, 0,
            0x07, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF
        ];
        Require(encoded.Equals(new BitString(bounds)));
        var withTail = new BitString([.. bounds, 1, 2, 3]);
        Require((await Call(context, Decode, withTail)).Equals(Tuple(interval, new BitString([1, 2, 3]))));
        var outside = Range(I(-edge - 1), I(edge));
        Require((await Call(context, Encode, outside)).Equals(new BitString([0, 0x20])));
    }

    private static async Task VerifyVersions(ProcessContext context)
    {
        var raw = new BitString([0, 1, 0, 0x20]);
        var older = new BitString([0, 1, 0, 0x40]);
        foreach (var version in new[] { OldestVersion, MiddleVersion, CurrentVersion })
        {
            var converted = await Call(
                context,
                ConvertType,
                I(version),
                version == OldestVersion ? older : raw
            );
            Require(converted.Equals(raw));
        }
        var unknown = await Call(
            context,
            ConvertType,
            I(CurrentVersion + 1),
            raw
        );
        Require(unknown.Equals(A(None)));
        Require((await Call(context, Decode, new BitString([]))).Equals(A(Done)));
    }

    private static async Task VerifyBroken(ProcessContext context)
    {
        var single = new BitString([0]);
        await FailureTrace(Call(context, Decode, single), A(ErlangErrorReasons.FunctionClause));
        var zeros = new BitString([0, 0]);
        await FailureTrace(Call(context, Decode, zeros), Tuple(A(ErlangErrorReasons.BadMatch), A(False)));
        var partial = new BitString([0x20, 0x20, 1, 2, 3]);
        var value = Tuple(I(LowerBoundMask), A(Signed), new BitString([1, 2, 3]));
        await FailureTrace(Call(context, Decode, partial), Tuple(A(ErlangErrorReasons.CaseClause), value));
        var unit = new BitString([0x80, 2]);
        var absent = Tuple(I(UnitMask), A(Unsigned), new BitString([]));
        await FailureTrace(Call(context, Decode, unit), Tuple(A(ErlangErrorReasons.CaseClause), absent));
    }
}
