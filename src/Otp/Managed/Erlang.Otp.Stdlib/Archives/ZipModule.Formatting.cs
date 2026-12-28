// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/zip.erl and include/zip.hrl.
// Copyright Ericsson AB 2006-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using F = Erlang.LocalFileNames;
using N = Erlang.ZipNames;
using Z = Erlang.ZlibNames;
using static Erlang.ZipLayout;

namespace Erlang;

internal sealed partial class ZipModule
{
    private async ValueTask<Term> Print(Term source, bool detail)
    {
        var settings = new Options { Input = InputType(source) };
        var state = await DeviceOpen(settings.Input, source, settings.Modes());
        var input = new InputChannel(this, settings.Input, state);
        try
        {
            using var frame = Frame(N.DoPrint, 2, 878);
            _ = await Central(input, settings, detail ? Operation.Long : Operation.Short);

            return Ok;
        }
        finally
        {
            _ = await input.Close();
        }
    }

    private async ValueTask<Term> PrintState(Term state, bool detail)
    {
        var name = detail ? N.StateLong : N.StateShort;
        if (state is not TupleTerm { Items: [Atom { Name: N.OpenZip }, ..], Items.Count: 10 } archive)
            throw Clause(name, detail ? 1860 : 1872, state);
        using (Frame(name, 1, detail ? 1861 : 1873))
            await PrintComment(archive.Items[StateComment]);
        using var active = Frame(name, 1, detail ? 1862 : 1874);
        foreach (var pair in Cons.Items(archive.Items[StateFiles]))
        {
            using var each = Frame(N.Each, 2, 1882);
            var entry = (TupleTerm)Pair(pair).Items[0];
            if (detail)
            {
                var metadata = (TupleTerm)entry.Items[EntryInfo];
                await PrintHeader(
                    entry.Items[EntryCompressed],
                    metadata.Items[Modified],
                    metadata.Items[Size],
                    entry.Items[EntryName],
                    entry.Items[EntryComment]
                );
            }
            else
                await PrintName(entry.Items[EntryName]);
        }

        return Ok;
    }

    private ValueTask<Term> Format(string format, params Term[] args)
        => Call(
            IoModuleNames.Module,
            N.Format,
            Term.String(format),
            Cons.From(args)
        );

    private ValueTask<Term> Feedback(Term name, bool create)
        => Format(create ? N.VerboseCreate : N.VerboseExtract, Quoted(name));

    private ValueTask<Term> PrintName(Term name) => Format(N.ShortFormat, name);

    private async ValueTask PrintComment(Term comment)
    {
        if (comment is not Nil)
            _ = await Format(N.CommentFormat, comment);
    }

    private async ValueTask PrintHeader(
        Term compressed,
        Term modified,
        Term original,
        Term name,
        Term comment
    )
    {
        var size = Number(original);
        var percentage = size == 0 ? new BigInteger(100)
            : new BigInteger(Math.Round((double)(Number(compressed) * 100) / (double)size, MidpointRounding.AwayFromZero));
        _ = await Format(
            N.LongFormat,
            compressed,
            DateText(modified),
            original,
            new Integer(percentage),
            name,
            comment
        );
    }

    // Preserve io_lib:format("~s ~2w ~s:~s ~w", ...) as an unflattened
    // argument inside the actual io:format/2 group-leader request.
    private Term DateText(Term date)
    {
        if (date is not TupleTerm
            {
                Items: [TupleTerm { Items: [Integer year, Integer month, Integer day] },
            TupleTerm { Items: [Integer hour, Integer minute, _] }]
            }) throw Match(date);
        if (month.Value < 1 || month.Value > ArchiveDateText.LastMonth) throw Clause(N.Month, 1519, month);

        return ArchiveDateText.Format(
            year,
            month,
            day,
            hour,
            minute
        );
    }

    // The private filename shape follows io_lib:write_string/1 and
    // string_char(unicode_as_unicode, ...). No general formatter is registered.
    private static Term Quoted(Term name)
    {
        var text = new List<Term> { Term.I('"') };
        foreach (var value in Cons.Items(name))
        {
            int code = (int)Number(value);
            if (code >= 160 || code is >= ' ' and <= '~' and not ('"' or '\\'))
            {
                text.Add(value);
                continue;
            }
            text.Add(Term.I('\\'));
            int escape = code switch
            {
                '"' or '\\' => code,
                '\n' => 'n',
                '\r' => 'r',
                '\t' => 't',
                '\v' => 'v',
                '\b' => 'b',
                '\f' => 'f',
                27 => 'e',
                127 => 'd',
                _ => -1
            };
            if (escape >= 0)
                text.Add(Term.I(escape));
            else
            {
                text.Add(Term.I('0' + (code >> 6)));
                text.Add(Term.I('0' + ((code >> 3) & 7)));
                text.Add(Term.I('0' + (code & 7)));
            }
        }
        text.Add(Term.I('"'));

        return Cons.From(text);
    }
}
