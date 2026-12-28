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
    private async ValueTask<Term> Fold(Term name, ReadSettings settings, bool extract)
    {
        if (Reader.From(name) is { } borrowed)
            return borrowed.Access is Atom { Name: N.Read }
                ? await FoldReader(borrowed, settings, extract)
                : Failure(Term.Tuple(Term.A(N.ReadMode), borrowed.Access));

        Term opened;
        try
        {
            using var frame = Frame(N.FoldRead, 4, 1895);
            opened = await Open(name, new Cons(Term.A(N.Read), Cons.From(settings.Modes)));
        }
        catch (ErlangException failure) when (failure.ExceptionClass == ErlangExceptionClasses.Throw)
        {
            return failure.Reason;
        }
        if (IsError(opened)) return opened;
        var value = Result(opened);
        var reader = Reader.From(value) ?? throw Match(value);
        try
        {
            return await FoldReader(reader, settings, extract);
        }
        finally
        {
            _ = await Close(value);
        }
    }

    private async ValueTask<Term> FoldReader(Reader reader, ReadSettings settings, bool extract)
    {
        Term accumulator = !extract || settings.Memory ? Nil.Value : Ok;
        try
        {
            return await ReadLoop(
                reader,
                settings,
                extract,
                accumulator
            );
        }
        catch (ErlangException failure) when (failure.ExceptionClass == ErlangExceptionClasses.Throw)
        {
            if (failure.Reason is TupleTerm { Items: [Atom { Name: F.Error }, TupleTerm { Items: [var reason, var control, var args] }] })
            {
                if (settings.Verbose) _ = await Call(
                    IoModuleNames.Module,
                    N.Format,
                    control,
                    args
                );

                return Failure(reason);
            }
            if (IsError(failure.Reason)) return failure.Reason;

            throw Choice(failure.Reason);
        }
    }

    private async ValueTask<Term> ReadLoop(
        Reader reader,
        ReadSettings settings,
        bool extract,
        Term accumulator
    )
    {
        var extra = new SortedDictionary<string, Term>(StringComparer.Ordinal);
        BigInteger total = 0;
        bool align = true;
        while (true)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            if (align) await Align(reader);
            var member = await GetHeader(reader);
            if (member == null) break;
            var header = member.Header;
            if (header.Type is ExtendedType or LongNameType or LongLinkType)
            {
                await ReadExtension(member, extra);
                align = true;
                continue;
            }
            await Merge(header, extra);
            extra.Clear();

            if (!extract)
            {
                accumulator = new Cons(header.Entry(settings.Verbose), accumulator);
                await Skip(member);
            }
            else
            {
                if (settings.Maximum is not Atom { Name: N.Infinity })
                {
                    total += header.Size;
                    if (new Integer(total).CompareTo(settings.Maximum) > 0)
                        return Failure(Term.A(N.TooBig));
                }
                if (settings.Files is not Atom { Name: N.All }
                    && !IsTrue(await Call(
                        OrdsetCoreNames.Module,
                        N.IsElement,
                        header.Name,
                        settings.Files
                    )))
                    await Skip(member);
                else if (settings.Memory)
                    accumulator = await ExtractMemory(member, settings, accumulator);
                else
                    await ExtractFile(member, settings);
            }

            align = member.Remaining.IsZero;
            if (!align) await Skip(member);
        }

        if (accumulator is Nil or Cons) return Success(await Lists(N.Reverse, accumulator));
        if (accumulator is Atom { Name: N.LeadingSlashTag })
        {
            _ = await Call(ErrorLoggerLibraryNames.Module, N.InfoMessage, Term.String(N.LeadingSlash));

            return Ok;
        }

        return accumulator;
    }

    private async ValueTask<Term> ExtractMemory(Member member, ReadSettings settings, Term accumulator)
    {
        var header = member.Header;
        using var frame = Frame(N.ExtractOne, 4, 432);
        var read = await MemberRead(member, header.Size);
        if (IsError(read)) throw Throw(read);
        if (read is not TupleTerm { Items: [Atom { Name: F.Ok }, BitString bytes] }) throw Choice(read);
        if (header.Kind == N.Regular)
        {
            if (settings.Verbose) _ = await Format(N.Extracted, header.Name);
            var entry = Term.Tuple(header.Name, bytes);
            if (accumulator is not (Nil or Cons)) throw Choice(Success(entry));

            return new Cons(entry, accumulator);
        }

        return header.Name is Cons first && first.Head.Equals(Term.I('/'))
            ? Term.A(N.LeadingSlashTag)
            : accumulator;
    }
}
