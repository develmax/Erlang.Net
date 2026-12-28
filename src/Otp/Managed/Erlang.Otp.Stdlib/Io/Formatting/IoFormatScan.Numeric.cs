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
    private async ValueTask<Term> IntegerField(Integer inputNumber, IoFormatField field)
    {
        int radix = field.Precision ?? M.DefaultBase;
        if (radix is < 2 or > M.MaximumBase) throw Invalid();
        Term digits = await Builtin(N.IntegerList, new Integer(BigInteger.Abs(inputNumber.Value)), I(radix));
        if (field.Control is 'b' or 'x' or '+')
            digits = Cons.From(Cons.Items(digits).Select(item =>
                item is Integer c && c.Value >= 'A' && c.Value <= 'Z' ? new Integer(c.Value + ('a' - 'A')) : item));
        if (field.Control is 'x' or 'X')
        {
            Term prefix = field.Args[1];
            if (prefix is Atom) prefix = await Builtin(N.AtomList, prefix);
            else if (!DeepCharacters(prefix))
                throw new ErlangException(Term.Tuple(A(ErlangErrorReasons.BadMatch), A(N.False)));
            digits = new Cons(prefix, digits);
        }
        if (field.Control is '+' or '#')
            digits = new Cons(Term.List(await Builtin(N.IntegerList, I(radix)), I('#')), digits);
        if (inputNumber.Value.Sign < 0) digits = new Cons(I('-'), digits);

        return await TermField(digits, field with { Precision = null, Unicode = false });
    }

    private static bool DeepCharacters(Term inputText)
    {
        var work = new Stack<Term>();
        work.Push(inputText);
        while (work.TryPop(out var item))
        {
            switch (item)
            {
                case Nil: break;
                case Cons { Head: Integer number, Tail: var tail }:
                    if (number.Value < 0 || number.Value > int.MaxValue || !System.Text.Rune.IsValid((int)number.Value))
                        return false;
                    work.Push(tail);
                    break;
                case Cons pair:
                    work.Push(pair.Tail);
                    work.Push(pair.Head);
                    break;
                default:
                    return false;
            }
        }

        return true;
    }

    private async ValueTask<Term> FloatField(FloatTerm number, IoFormatField field)
    {
        int precision = field.Precision ?? M.DefaultPrecision;
        char control = field.Control;
        if (precision < 1 || control == 'e' && precision < 2) throw Invalid();
        if (precision > M.MaxFlatField) throw TooLarge();
        if (control == 'g')
        {
            int exponent = Math.Abs(number.Value) switch
            {
                < 0.1 => -2,
                < 1.0 => -1,
                < 10.0 => 0,
                < 100.0 => 1,
                < 1000.0 => 2,
                < 10000.0 => 3,
                _ => int.MaxValue
            };
            if (precision - 1 > exponent && exponent >= -1)
            {
                control = 'f';
                precision -= exponent + 1;
            }
            else
            {
                control = 'e';
                precision = Math.Max(2, precision);
            }
        }
        string source = Term.Text(await Builtin(M.FloatList, number));
        int marker = source.IndexOf('e');
        if (marker < 0) throw Invalid();
        int power = int.Parse(source.AsSpan(marker + 1), System.Globalization.CultureInfo.InvariantCulture);
        string digits = source[..marker].TrimStart('-').Replace(M.DecimalPoint, string.Empty, StringComparison.Ordinal);
        string sign = double.IsNegative(number.Value) ? M.Negative : string.Empty;
        string text = control == 'e' ? Scientific(digits, power, precision) : Fixed(digits, power, precision);

        return await TermField(Term.String(sign + text), field with { Precision = field.Width, Unicode = false });
    }

    private static string Scientific(string digits, int power, int precision)
    {
        string rounded = Round(digits, precision);
        if (rounded.Length > precision)
        {
            power++;
            rounded = rounded[..precision];
        }

        return rounded.Insert(1, M.DecimalPoint) + (power < 0 ? M.Exponent : M.ExponentPlus)
            + power.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string Fixed(string digits, int power, int precision)
    {
        if (power < 0) digits = new string('0', -power) + digits;
        int before = Math.Max(1, power + 1);
        string rounded = Round(digits, before + precision);

        return rounded.Insert(rounded.Length - precision, M.DecimalPoint);
    }

    // OTP rounds the printed decimal digits. A second floating-point
    // conversion would introduce a different tie rule at half units.
    private static string Round(string digits, int length)
    {
        if (digits.Length <= length) return digits.PadRight(length, '0');
        if (digits[length] < '5') return digits[..length];
        var chars = digits[..length].ToCharArray();
        for (int index = length - 1; index >= 0; index--)
        {
            if (chars[index] < '9')
            {
                chars[index]++;

                return new string(chars);
            }
            chars[index] = '0';
        }

        return '1' + new string(chars);
    }
}
