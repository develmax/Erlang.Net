// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/kernel/src/file_io_server.erl, cafu/6 and cbv/2.
// Copyright Ericsson AB 2000-2025. See licenses/OTP-LICENSE.txt.
using static Erlang.FileIoNames;

namespace Erlang;

internal sealed partial class FileIoServer
{
    private const int CharacterSlice = 1024;

    private static async ValueTask<Term> CountAndFind(
        ProcessContext caller,
        Term data,
        Term count,
        Term kind
    )
    {
        Term none = Term.A(NoOffset);
        int length = 0, index = 0;
        Term? saved = null;

        bool Reached() => count is Integer n && n.Value == length;

        bool Negative() => count is Integer n && n.Value < length || count is FloatTerm f && f.Value < length;

        Term Result(Term offset) => Term.Tuple(Term.I(length), offset);
        if (data is BitString { IsBinary: true, BitLength: 0 }) return Result(Reached() ? Term.I(0) : none);
        if (kind is not (Atom { Name: Unicode or FileProtocol.Utf8 }
            or TupleTerm { Items: [Atom { Name: Utf16 or Utf32 }, Atom { Name: Little or Big }] }))
        {
            if (Reached()) return Result(Term.I(0));
            throw new ErlangException(ErlangErrorReasons.FunctionClause);
        }
        if (data is not BitString { IsBinary: true } input)
        {
            if (Reached()) return Result(Term.I(0));
            throw new ErlangException(Term.A(InvalidUnicode), ErlangExceptionClasses.Exit);
        }
        var bytes = input.ToArray();
        while (index < bytes.Length)
        {
            int width = Next(bytes.AsSpan(index), kind, out _);
            if (width <= 0)
            {
                // cafu returns the saved position when it reaches the requested
                // count exactly, even if the following bytes are malformed.
                if (Reached()) return Result(Term.I(index));
                if (!Partial(kind, bytes.AsSpan(index)))
                    throw new ErlangException(Term.A(InvalidUnicode), ErlangExceptionClasses.Exit);

                return Result(saved ?? (index == 0 ? none : Term.I(index)));
            }
            if (Reached()) saved = Term.I(index);
            else if (Negative()) saved ??= none;
            else if (count is not Integer and not FloatTerm) throw new ErlangException(ErlangErrorReasons.BadArithmetic);
            index += width;
            if (++length % CharacterSlice == 0) await caller.BumpReductionsAsync(CharacterSlice);
        }

        return Result(Reached() ? Term.I(index) : saved ?? none);
    }

    // OTP distinguishes incomplete units from invalid data by the prefix
    // shape, including some UTF-8 prefixes a strict decoder rejects early.
    private static bool Partial(Term kind, ReadOnlySpan<byte> tail)
    {
        if (kind is Atom)
            return tail is [>= 0xc0 and < 0xe0]
                or [>= 0xe0 and < 0xf0]
                or [>= 0xe0 and < 0xf0, >= 0x80 and < 0xc0]
                or [>= 0xf0 and < 0xf8]
                or [>= 0xf0 and < 0xf8, >= 0x80 and < 0xc0]
                or [>= 0xf0 and < 0xf8, >= 0x80 and < 0xc0, >= 0x80 and < 0xc0];
        var pair = (TupleTerm)kind;
        bool little = pair.Items[1] is Atom { Name: Little };
        if (pair.Items[0] is Atom { Name: Utf16 })
            return little
                ? tail is [_] or [_, >= 0xd8 and < 0xdc] or [_, >= 0xd8 and < 0xdc, _]
                : tail is [< 0xdc or >= 0xe0] or [>= 0xd8 and < 0xdc, _]
                    or [>= 0xd8 and < 0xdc, _, >= 0xdc and < 0xe0];
        if (little && tail is [>= 0xfe, 0xff, 0]) return false;

        return little
            ? tail is [_] or [_, _] or [_, _, > 0 and <= 0x10] or [_, < 0xd8 or >= 0xe0, 0]
            : tail is [0] or [0, <= 0x10] or [0, > 0 and <= 0x10, _] or [0, 0, < 0xd8 or >= 0xe0];
    }
}
