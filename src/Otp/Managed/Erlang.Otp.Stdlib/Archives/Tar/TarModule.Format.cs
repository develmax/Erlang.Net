// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/erl_tar.erl and erl_tar.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using Erlang.Otp;
using F = Erlang.LocalFileNames;
using N = Erlang.TarNames;
using Z = Erlang.ZlibNames;
using static Erlang.TarLayout;

namespace Erlang;

internal sealed partial class TarModule
{
    private async ValueTask<Term> Text(string control, params Term[] arguments)
    {
        var formatter = new ProcLibReportFormatControls(new ProcLibReportPrettyPrinter(context.Runtime));
        var output = formatter.Format(control, arguments, ProcLibReportFormatAtoms.Unlimited);

        return await Lists(N.Flatten, output);
    }

    private async ValueTask<Term> FormatError(Term reason)
    {
        var names = new Stack<Term>();
        while (reason is TupleTerm { Items: [var name, var item] }
            && name is not Atom { Name: N.Header or N.SparseEntry or N.Misaligned or N.Sparse01 }
            && !(name is Atom { Name: N.InvalidHeader } && item is Atom { Name: N.NegativeSize }))
        {
            names.Push(name);
            reason = item;
        }

        Term result = reason switch
        {
            Atom { Name: N.InvalidChecksum } => Term.String(N.ChecksumError),
            Atom { Name: N.Header } => Term.String(N.HeaderError),
            TupleTerm { Items: [Atom { Name: N.Header }, var detail] } => await Text(N.HeaderReason, detail),
            TupleTerm { Items: [Atom { Name: N.InvalidHeader }, Atom { Name: N.NegativeSize }] } => Term.String(N.NegativeError),
            Atom { Name: N.SparseSize } => Term.String(N.SparseSizeError),
            Atom { Name: N.SparseEntry } => Term.String(N.SparseEntryError),
            TupleTerm { Items: [Atom { Name: N.SparseEntry }, var cause] } => await Text(N.SparseReason, cause),
            Atom { Name: N.InvalidEnd } => Term.String(N.EndError),
            Atom { Name: N.Eof } => Term.String(N.EofError),
            Atom { Name: N.Overflow } => Term.String(N.OverflowError),
            TupleTerm { Items: [Atom { Name: N.Misaligned }, var position] } => await Text(N.MisalignedError, Term.I(BlockSize), position),
            Atom { Name: N.Sparse10 } => Term.String(N.Sparse10Error),
            TupleTerm { Items: [Atom { Name: N.Sparse01 }, var version] } => await Text(N.Sparse01Error, version),
            Atom { Name: N.UnsafePath } => Term.String(N.UnsafePathError),
            Atom { Name: N.TooBig } => Term.String(N.TooBigError),
            Atom => await File(N.FormatError, reason),
            _ => await Text(N.OtherError, reason)
        };
        while (names.TryPop(out var prefix))
            result = await Text(N.LocatedError, prefix, result);

        return result;
    }

    private ValueTask<Term> Format(string format, params Term[] args)
        => Call(
            IoModuleNames.Module,
            N.Format,
            Term.String(format),
            Cons.From(args)
        );

    private async ValueTask<Term> Print(Term name, bool verbose)
    {
        if (!verbose && name is not (Nil or Cons or BitString { IsBinary: true }))
            throw Clause(N.Short, 614, name);
        var listing = await Table(name, verbose ? Term.List(Term.A(N.Verbose)) : Nil.Value);
        if (IsError(listing)) return listing;

        foreach (var entry in Cons.Items(Result(listing)))
        {
            if (!verbose)
                RequireOk(await Format(N.ShortFormat, entry));
            else
                await PrintHeader(entry);
        }

        return Ok;
    }

    private async ValueTask PrintHeader(Term entry)
    {
        if (entry is not TupleTerm { Items: [var name, Atom type, var size, var time, Integer mode, var user, var group] })
            throw Clause(N.PrintHeader, 638, entry);
        char kind = type.Name switch
        {
            N.Regular => '-',
            N.Directory => 'd',
            N.Link => 'l',
            N.Symlink => 's',
            N.Char => 'c',
            N.Block => 'b',
            N.Fifo => 'f',
            _ => '?'
        };
        var access = N.Permissions.ToCharArray();
        for (int i = 0; i < access.Length; i++)
            if (((mode.Value >> (access.Length - i - 1)) & 1) == 0) access[i] = '-';
        _ = await Format(
            N.LongFormat,
            Term.List(Term.I(kind)),
            Term.String(new string(access)),
            user,
            group,
            size,
            await DateText(time),
            name
        );
    }

    private async ValueTask<Term> DateText(Term seconds)
    {
        var epoch = Term.Tuple(
            Term.Tuple(Term.I(1970), Term.I(1), Term.I(1)),
            Term.Tuple(Term.I(0), Term.I(0), Term.I(0))
        );
        var start = await Call(CalendarLibraryNames.Module, N.CalendarSeconds, epoch);
        var utc = await Call(CalendarLibraryNames.Module, N.CalendarDate, new Integer(Number(start) + Number(seconds)));
        var date = await Call(CalendarLibraryNames.Module, N.CalendarLocal, utc);
        if (date is not TupleTerm
            {
                Items: [TupleTerm { Items: [Integer year, Integer month, Integer day] },
            TupleTerm { Items: [Integer hour, Integer minute, _] }]
            }) throw Match(date);
        if (month.Value < 1 || month.Value > ArchiveDateText.LastMonth) throw Clause(N.Month, 674, month);

        return ArchiveDateText.Format(
            year,
            month,
            day,
            hour,
            minute
        );
    }
}
