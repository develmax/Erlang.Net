// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/io_lib.erl and io_lib_format.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using Erlang.Otp;
using N = Erlang.IoFormatScanNames;
using M = Erlang.IoFormatTextNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class IoFormatScan
{
    private static Term Repeat(Term item, int count)
    {
        if (count < 0) throw Invalid();
        if (count > M.MaxFlatField) throw TooLarge();
        if (count == 0) return Nil.Value;
        if (count == 1) return Term.List(item);
        if (count == 2) return Term.List(item, item);
        if (count == 3) return Term.List(item, item, item);
        Term half = Repeat(item, count >> 1);
        Term both = new Cons(half, half);

        return (count & 1) == 0 ? both : new Cons(item, both);
    }

    private static Term Adjust(Term value, Term pad, bool left)
        => pad is Nil ? value : left ? new Cons(value, pad) : new Cons(pad, value);

    private static Term Characters(Term value, IoFormatField field)
    {
        int count = field.Precision ?? field.Width ?? 1;
        int width = field.Width ?? count;
        if (width < count) throw Invalid();

        return Adjust(Repeat(value, count), Repeat(field.Pad, width - count), field.Left);
    }

    private async ValueTask<Term> TermField(Term value, IoFormatField field)
    {
        if ((field.Width ?? field.Precision) is not int width) return value;
        int length = await Length(value, field.Unicode);
        int precision = Math.Min(length, Math.Min(width, field.Precision ?? width));
        if (precision < 0) throw Invalid();

        return Adjust(
            length > precision ? Repeat(I('*'), precision) : value,
            Repeat(field.Pad, width - precision),
            field.Left
        );
    }

    private async ValueTask<Term> StringField(Term value, IoFormatField field)
    {
        if ((field.Width ?? field.Precision) is not int width) return value;
        int precision = field.Precision ?? width;
        if (width < precision || precision < 0) throw Invalid();
        int length = await Length(value);
        if (length > precision)
        {
            value = field.Unicode
                ? await StringCall(
                    M.Slice,
                    value,
                    I(0),
                    I(precision)
                )
                : Cons.From(ProcLibReportControlText.Characters(value).Take(precision).Select(c => (Term)I(c)));
        }
        else if (length < precision)
        {
            var pad = Repeat(field.Pad, precision - length);
            if (width == precision) return Adjust(value, pad, !field.Width.HasValue || field.Left);
            value = new Cons(value, pad);
        }

        return Adjust(value, Repeat(field.Pad, width - precision), field.Left);
    }

    private async ValueTask<Term?> Small(IoFormatField field)
    {
        var values = field.Args;
        switch (field.Control)
        {
            case 's' when values is [Atom atom]:
                var chars = await Builtin(N.AtomList, atom);
                if (!field.Unicode)
                    chars = ConvertText(chars, false);

                return await StringField(chars, field);
            case 'b' or 'B' or '+' or '#' when values is [Integer]:
            case 'x' or 'X' when values is [Integer, _]:
                return await IntegerField((Integer)values[0], field);
            case 'e' or 'f' or 'g' when values is [FloatTerm value]:
                return await FloatField(value, field);
            case 'c' when values is [Integer number]:
                return Characters(field.Unicode ? number : new Integer(number.Value & M.Latin1Mask), field);
            case '~' when values.Length == 0:
                return Characters(I('~'), field);
            case 'n' when values.Length == 0:
                if (field.Width.HasValue && field.Left) throw Invalid();

                return Repeat(I('\n'), field.Width ?? 1);
            case 'i' when values.Length == 1:
                return Nil.Value;
            default:
                return null;
        }
    }

    private async ValueTask<Term> Limited(IoFormatField field, BigInteger allowed, BigInteger indent)
    {
        switch (field.Control)
        {
            case 's' when field.Args is [var inputText]:
                bool unrestricted = allowed.Sign < 0 || field.Width is int width && allowed >= width;
                var text = unrestricted ? ConvertText(inputText, field.Unicode)
                    : field.Unicode ? await LimitedUnicode(inputText, allowed)
                    : await LimitedLatin(inputText, allowed);
                if (allowed.Sign >= 0 && field.Width is int current)
                    field = field with { Width = Math.Max(M.Ellipsis.Length, (int)BigInteger.Min(current, allowed)) };

                return await StringField(text, field);
            case 'p' or 'w' when field.Args.Length == 1:
            case 'P' or 'W' when field.Args is [_, Integer]:
                return await RenderField(field, allowed, indent);
            default:
                throw Invalid();
        }
    }
}
