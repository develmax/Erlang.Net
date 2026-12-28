// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/erl_tar.erl and erl_tar.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using F = Erlang.LocalFileNames;
using N = Erlang.TarNames;
using Z = Erlang.ZlibNames;
using static Erlang.TarLayout;

namespace Erlang;

internal sealed partial class TarModule
{
    private sealed class Header
    {
        internal Term Name { get; set; } = Nil.Value;
        internal Term Link { get; set; } = Nil.Value;
        internal Term UserName { get; set; } = Nil.Value;
        internal Term GroupName { get; set; } = Nil.Value;
        internal BigInteger Mode { get; set; } = DefaultMode;
        internal BigInteger User { get; set; }
        internal BigInteger Group { get; set; }
        internal BigInteger Size { get; set; }
        internal BigInteger Modified { get; set; }
        internal BigInteger Accessed { get; set; }
        internal BigInteger Created { get; set; }
        internal BigInteger Major { get; set; }
        internal BigInteger Minor { get; set; }
        internal byte Type { get; set; }

        internal string Kind => Type switch
        {
            FileType or 0 or SparseType or ContinuousType => N.Regular,
            HardLinkType => N.Link,
            SymlinkType => N.Symlink,
            CharacterType => N.Char,
            BlockType => N.Block,
            DirectoryType => N.Directory,
            FifoType => N.Fifo,
            _ => N.Unknown
        };

        internal Term Entry(bool verbose) => verbose
            ? Term.Tuple(
                Name,
                Term.A(Kind),
                new Integer(Size),
                new Integer(Modified),
                new Integer(Mode),
                new Integer(User),
                new Integer(Group)
            )
            : Name;
    }

    private static int Checksum(ReadOnlySpan<byte> block, bool signed = false)
    {
        int sum = 0;
        for (int i = 0; i < BlockSize; i++)
        {
            int code = block[i];
            if (i is >= ChecksumOffset and < TypeOffset) code = ' ';
            sum += signed ? unchecked((sbyte)code) : code;
        }

        return sum;
    }

    private static BigInteger Octal(ReadOnlySpan<byte> data)
    {
        BigInteger number = 0;
        foreach (var value in data)
        {
            if (value is 0 or (byte)' ') continue;
            int digit = value - '0';
            if ((digit & 7) != digit) throw Throw(Failure(Term.A(N.InvalidChecksum)));
            number = (number << 3) | digit;
        }

        return number;
    }

    private static BigInteger Numeric(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0 || (data[0] & 0x80) == 0) return Octal(data);

        // Match OTP 29.2.1 parse_numeric/1, including its original bit
        // polarity and the two signed 64-bit overflow checks.
        int inversion = (data[0] & 0x40) != 0 ? 0 : 0xff;
        ulong number = 0;
        for (int index = 0; index < data.Length; index++)
        {
            int current = data[index] ^ inversion;
            if (index == 0) current &= 0x7f;
            if ((number >> 56) != 0) throw Throw(Failure(Term.A(N.Overflow)));
            number = (number << 8) | (byte)current;
        }
        if (number > long.MaxValue) throw Throw(Failure(Term.A(N.Overflow)));

        return inversion == 0xff ? ~(long)number : (long)number;
    }

    private ValueTask<Term> ParseString(ReadOnlySpan<byte> field)
    {
        int zero = field.IndexOf((byte)0);

        return DecodeString(new BitString(zero < 0 ? field : field[..zero]));
    }

    private async ValueTask<Term> DecodeString(BitString prefix)
    {
        var text = await Call(UnicodeNativeNames.Module, N.Decode, prefix);

        return text switch
        {
            Nil or Cons => text,
            TupleTerm { Items: [Atom { Name: N.Incomplete }, _, _] } => await Bif(N.BinaryList, prefix),
            _ => throw Throw(Failure(Term.Tuple(Term.A(N.Header), Term.A(N.InvalidString))))
        };
    }
}
