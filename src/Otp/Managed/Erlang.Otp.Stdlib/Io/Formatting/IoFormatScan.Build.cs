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
    private static IoFormatField ParseField(MapTerm spec)
    {
        Term Get(string key) => spec.TryGet(A(key), out var value) && value is not null ? value : throw Invalid();

        int? FieldValue(string key) => Get(key) is Atom { Name: N.None } ? null : Number(Get(key));
        int c = Number(Get(N.Character));
        Term[] values = Get(N.Args) switch
        {
            Nil => [],
            Cons { Head: var first, Tail: Nil } => [first],
            Cons { Head: var a, Tail: Cons { Head: var b, Tail: Nil } } => [a, b],
            _ => throw Invalid()
        };
        if (c is < 0 or > char.MaxValue) throw Invalid();

        return new IoFormatField(
            (char)c,
            values,
            FieldValue(N.Width),
            FieldValue(N.Precision),
            Get(N.Adjust) is Atom { Name: N.Left },
            Get(N.Pad),
            Get(N.Encoding) is Atom { Name: N.Unicode },
            Get(N.Strings) is Atom { Name: N.True },
            spec.TryGet(A(N.MapsOrder), out var order) && order is not null ? order : A(N.Undefined)
        );
    }

    private async ValueTask<Term> BuildText(Term items, Term options)
    {
        BigInteger limit = await Limit(options);
        var output = new List<Term>();
        var deferred = new Dictionary<int, IoFormatField>();
        int pretty = 0;
        BigInteger other = 0;
        while (items is Cons cell)
        {
            await context.ReduceAsync();
            items = cell.Tail;
            if (cell.Head is MapTerm spec)
            {
                var field = ParseField(spec);
                var rendered = await Small(field);
                if (rendered is null)
                {
                    if (field.Control is 'p' or 'P') pretty++;
                    else if (field.Control is not ('w' or 'W' or 's')) throw Invalid();
                    deferred.Add(output.Count, field);
                    output.Add(spec);
                }
                else
                {
                    int offset = output.Count;
                    await Flatten(rendered, output);
                    other += output.Count - offset;
                }
            }
            else
            {
                other += cell.Head switch
                {
                    Integer => 1,
                    Nil or Cons => await Length(cell.Head),
                    BitString { IsBinary: true } => await Length(cell.Head, true),
                    _ => throw Invalid()
                };
                output.Add(cell.Head);
            }
        }
        if (items is not Nil) throw Invalid();
        if (deferred.Count == 0) return Cons.From(output);
        limit = Subtract(limit, other);
        int count = deferred.Count;
        BigInteger indent = 0;
        for (int index = 0; index < output.Count; index++)
        {
            if (!deferred.TryGetValue(index, out var field))
            {
                indent = Advance(output[index], indent);
                continue;
            }
            await context.ReduceAsync();
            var allowed = limit.Sign < 0 ? limit : limit / count;
            var rendered = await Limited(field, allowed, indent);
            output[index] = rendered;
            if (field.Control is 'p' or 'P') pretty--;
            count--;
            if (limit.Sign >= 0) limit = Subtract(limit, await Length(rendered));
            if (pretty > 0) indent = ((Integer)await Indentation(rendered, new Integer(indent))).Value;
        }

        return Cons.From(output);
    }

    private async ValueTask<int> Length(Term value, bool graphemes = false)
    {
        if (!graphemes)
        {
            try
            {
                return Number(await Builtin(M.IolistSize, value));
            }
            catch (ErlangException error) when (error.Reason is Atom { Name: ErlangErrorReasons.BadArgument })
            {
                // A Unicode scalar outside Latin-1 takes the string:length/1 branch.
            }
        }

        return Number(await StringCall(M.Length, value));
    }

    private async ValueTask Flatten(Term source, List<Term> output)
    {
        var work = new Stack<Term>();
        work.Push(source);
        int steps = 0;
        while (work.TryPop(out var term))
        {
            if (++steps == M.InlineChunk)
            {
                await context.ReduceAsync();
                steps = 0;
            }
            switch (term)
            {
                case Cons cell:
                    work.Push(cell.Tail);
                    work.Push(cell.Head);
                    break;
                case Nil:
                    break;
                case Integer:
                    output.Add(term);
                    break;
                default:
                    throw Invalid();
            }
        }
    }
}
