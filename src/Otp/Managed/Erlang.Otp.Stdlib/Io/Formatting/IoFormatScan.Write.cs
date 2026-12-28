// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/io_lib.erl and io_lib_format.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using Erlang.Otp;
using M = Erlang.IoFormatTextNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class IoFormatScan
{
    private static Term Dots => Term.String(M.Ellipsis);

    private static int Child(int depth) => depth < 0 ? -1 : depth - 1;

    private async ValueTask<Term> WriteValue(
        Term value,
        int depth,
        Atom encoding,
        Term order
    )
    {
        if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack()) throw TooLarge();
        await context.ReduceAsync();
        if (depth == 0) return Dots;
        switch (value)
        {
            case Cons:
                if (depth == 1) return Term.String(M.HiddenList);
                var list = new List<Term>();
                while (value is Cons cell)
                {
                    if (depth == 1)
                    {
                        list.Add(I('|'));
                        list.AddRange(Cons.Items(Dots));
                        value = Nil.Value;
                        break;
                    }
                    if (list.Count > 0) list.Add(I(','));
                    depth = Child(depth);
                    list.Add(await WriteValue(
                        cell.Head,
                        depth,
                        encoding,
                        order
                    ));
                    value = cell.Tail;
                }
                if (value is not Nil)
                {
                    list.Add(I('|'));
                    if (depth == 1) list.AddRange(Cons.Items(Dots));
                    else list.Add(await WriteValue(
                        value,
                        Child(depth),
                        encoding,
                        order
                    ));
                }

                return Term.List(I('['), Cons.From(list), I(']'));
            case TupleTerm tuple when tuple.Items.Count > 0:
                if (depth == 1) return Term.String(M.HiddenTuple);
                var body = new List<Term>();
                foreach (var member in tuple.Items)
                {
                    if (body.Count > 0) body.Add(I(','));
                    if (depth == 1)
                    {
                        body.AddRange(Cons.Items(Dots));
                        break;
                    }
                    depth = Child(depth);
                    body.Add(await WriteValue(
                        member,
                        depth,
                        encoding,
                        order
                    ));
                }

                return Term.List(I('{'), Cons.From(body), I('}'));
            case Atom when UseAtomWriter:
                return await AtomText(value, encoding);
            case BitString binary:
                return await WriteBinary(binary, depth);
            case MapTerm map:
                return await WriteMap(
                    map,
                    depth,
                    encoding,
                    order
                );
            case NativeRecordTerm record:
                return await WriteRecord(
                    record,
                    depth,
                    encoding,
                    order
                );
            default:
                return new ProcLibReportPrettyPrinter(context.Runtime).Write(value, encoding);
        }
    }

    private async ValueTask<Term> WriteBinary(BitString binary, int depth)
    {
        var items = new List<Term>();
        var bytes = binary.ToArray();
        for (int index = 0; index < bytes.Length; index++)
        {
            if (index % M.InlineChunk == 0) await context.ReduceAsync();
            if (index > 0) items.Add(I(','));
            if (depth == 1)
            {
                items.Add(Dots);
                break;
            }
            int bits = Math.Min(8, binary.BitLength - index * 8);
            items.Add(Decimal(bytes[index] >> (8 - bits)));
            if (bits < 8)
            {
                items.Add(I(':'));
                items.Add(Decimal(bits));
            }
            depth = Child(depth);
        }

        return Term.List(
            I('<'),
            I('<'),
            Cons.From(items),
            I('>'),
            I('>')
        );
    }

    private static Term Decimal(int value)
        => Term.String(value.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private async ValueTask<Term> WriteMap(
        MapTerm map,
        int depth,
        Atom encoding,
        Term order
    )
    {
        if (depth == 1) return Term.String(M.EmptyMap);
        var entries = await Sorted(map, order);
        if (entries.Count == 0) return Term.String(M.EmptyMap);
        int pairDepth = Child(depth);
        var body = new List<Term>();
        foreach (var entry in entries)
        {
            if (body.Count > 0) body.Add(I(','));
            body.Add(Term.List(
                await WriteValue(
                    entry.Key,
                    pairDepth,
                    encoding,
                    order
                ),
                Term.String(M.Association),
                await WriteValue(
                    entry.Value,
                    pairDepth,
                    encoding,
                    order
                )
            ));
            depth = Child(depth);
            if (depth == 1)
            {
                body.Add(I(','));
                body.AddRange(Cons.Items(Dots));
                break;
            }
        }

        return Term.List(
            I('#'),
            I('{'),
            Cons.From(body),
            I('}')
        );
    }

    private async ValueTask<Term> WriteRecord(
        NativeRecordTerm record,
        int depth,
        Atom encoding,
        Term order
    )
    {
        var body = new List<Term>();
        for (int index = 0; index < record.FieldNames.Count; index++)
        {
            if (depth == 1)
            {
                body.AddRange(Cons.Items(Dots));
                break;
            }
            body.Add(await AtomText(record.FieldNames[index], encoding));
            body.Add(Term.String(M.Assignment));
            depth = Child(depth);
            body.Add(await WriteValue(
                record.Values[index],
                depth,
                encoding,
                order
            ));
            if (index + 1 < record.FieldNames.Count) body.Add(Term.String(M.Separator));
        }

        return Term.List(
            I('#'),
            await AtomText(record.Module, encoding),
            I(':'),
            await AtomText(record.Name, encoding),
            I('{'),
            Cons.From(body),
            I('}')
        );
    }
}
