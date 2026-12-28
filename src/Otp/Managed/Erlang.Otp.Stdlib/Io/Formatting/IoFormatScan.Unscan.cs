// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/io_lib.erl and io_lib_format.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using N = Erlang.IoFormatScanNames;

namespace Erlang;

internal sealed partial class IoFormatScan
{
    private async ValueTask<Term> Unscan(Term items)
    {
        var text = new List<Term>();
        var fields = new List<MapTerm>();
        Term tail = items;
        while (tail is Cons entry)
        {
            await context.ReduceAsync();
            if (entry.Head is Integer) text.Add(entry.Head);
            else if (entry.Head is MapTerm spec && HasFields(spec))
            {
                fields.Add(spec);
                await Print(spec, text);
            }
            else throw Clause(N.Print, 177, tail);
            tail = entry.Tail;
        }
        if (tail is not Nil) throw Clause(N.Print, 177, tail);

        Term arguments = Nil.Value;
        for (int i = fields.Count - 1; i >= 0; i--)
        {
            var spec = fields[i];
            if (!spec.TryGet(Term.A(N.Args), out var values) || values == null) continue;
            arguments = await Builtin(N.Append, values, arguments);
            if (spec.TryGet(Term.A(N.MapsOrder), out var order)
                && order is FunctionTerm { Arity: 2 } or Atom { Name: N.Reversed })
                arguments = new Cons(order, arguments);
        }

        return Term.Tuple(Cons.From(text), arguments);
    }

    private static bool HasFields(MapTerm spec) =>
        spec.TryGet(Term.A(N.Character), out _) && spec.TryGet(Term.A(N.Width), out _)
        && spec.TryGet(Term.A(N.Adjust), out _) && spec.TryGet(Term.A(N.Precision), out _)
        && spec.TryGet(Term.A(N.Pad), out _) && spec.TryGet(Term.A(N.Encoding), out _)
        && spec.TryGet(Term.A(N.Strings), out _);

    private async ValueTask Print(MapTerm spec, List<Term> text)
    {
        Term Get(string name) => spec.Get(Term.A(name));
        var width = Get(N.Width);
        var precision = Get(N.Precision);
        var pad = Get(N.Pad);
        var encoding = Get(N.Encoding);
        var strings = Get(N.Strings);
        text.Add(Term.I('~'));
        if (width is not Atom { Name: N.None })
        {
            var adjust = Get(N.Adjust);
            if (adjust is Atom { Name: N.Left }) width = await Builtin(N.Minus, width);
            else if (adjust is not Atom { Name: N.Right }) throw Clause(
                N.PrintField,
                193,
                width,
                adjust
            );
            text.AddRange(Cons.Items(await Builtin(N.IntegerList, width)));
        }
        bool space = pad.Equals(Term.I(' '));
        if (precision is not Atom { Name: N.None })
        {
            text.Add(Term.I('.'));
            text.AddRange(Cons.Items(await Builtin(N.IntegerList, precision)));
        }
        else if (!space) text.Add(Term.I('.'));
        if (!space)
        {
            text.Add(Term.I('.'));
            text.Add(pad);
        }
        if (encoding is Atom { Name: N.Unicode }) text.Add(Term.I('t'));
        else if (encoding is not Atom { Name: N.Latin }) throw Clause(N.PrintEncoding, 204, encoding);
        if (strings is Atom { Name: N.False }) text.Add(Term.I('l'));
        else if (strings is not Atom { Name: N.True }) throw Clause(N.PrintStrings, 207, strings);
        if (spec.TryGet(Term.A(N.MapsOrder), out var order) && order != null)
        {
            if (order is Atom { Name: N.Ordered }) text.Add(Term.I('k'));
            else if (order is Atom { Name: N.Reversed } or FunctionTerm { Arity: 2 }) text.Add(Term.I('K'));
            else if (order is not Atom { Name: N.Undefined }) throw Clause(N.PrintMapsOrder, 210, order);
        }
        text.Add(Get(N.Character));
    }
}
