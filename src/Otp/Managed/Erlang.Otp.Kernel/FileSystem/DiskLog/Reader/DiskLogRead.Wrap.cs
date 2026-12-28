// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server,wrap_log_reader}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using D = Erlang.DiskLogStorageNames;
using F = Erlang.LocalFileNames;
using H = Erlang.DiskLogLayout;
using K = Erlang.FileProtocol;
using N = Erlang.DiskLogReadNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class DiskLogRead
{
    private sealed record Reader(
        Term Descriptor,
        Term Continuation,
        Term File,
        Term Number,
        Term Modified,
        Term First
    )
    {
        internal TupleTerm Encode() => T(
            A(N.Record),
            Descriptor,
            Continuation,
            File,
            Number,
            Modified,
            First
        );

        internal static Reader Parse(Term value, Func<ErlangException> clause)
        {
            if (value is not TupleTerm { Items: [Atom { Name: N.Record }, var fd, var cont, var file, var number, var modified, var first] })
                throw clause();

            return new Reader(
                fd,
                cont,
                file,
                number,
                modified,
                first
            );
        }
    }

    private async ValueTask<Term> Wrap(string function, IReadOnlyList<Term> args, Func<ErlangException> clause)
    {
        if (function == F.Open)
        {
            if (args.Count == 2 && args[1] is not Integer) throw clause();
            Term file = args[0] is Atom ? await Runtime(ErlangAtomBifNames.AtomToList, args[0]) : args[0];
            if (file is not (Cons or Nil)) throw clause();

            return await Open(file, args.Count == 2 ? (Integer)args[1] : null);
        }

        var reader = Reader.Parse(args[0], clause);
        if (function == F.Close) return await File(F.Close, reader.Descriptor);

        return await Chunk(reader, Limit(args.Count == 1 ? A(K.Infinity) : args[1], clause));
    }

    private async ValueTask<Term> Index(Term file)
    {
        Term index;
        try
        {
            index = await Call(D.Module, D.ReadIndexFile, file);
        }
        catch (ErlangException ex)
        {
            index = ex.ExceptionClass switch
            {
                ErlangExceptionClasses.Throw => ex.Reason,
                ErlangExceptionClasses.Exit => T(A(D.Exit), ex.Reason),
                _ => T(A(D.Exit), T(ex.Reason, context.CaptureSourceFailure(ex).StackTraceTerm))
            };
        }
        if (index is TupleTerm { Items: [Atom { Name: K.Error }, _] } || index.Equals(T(
            I(1),
            I(0),
            I(0),
            I(0)
        )))
            return Failure(N.IndexMissing, file);

        return T(A(K.Ok), index);
    }

    private async ValueTask<Term> Open(Term file, Integer? selected)
    {
        var index = await Index(file);
        if (index is not TupleTerm { Items: [Atom { Name: K.Ok }, TupleTerm { Items: [Integer current, _, _, Integer count] }] })
            return index;
        var files = count.Value;
        var latest = current.Value;
        if (selected is not null)
        {
            if (selected.Value > files && !(latest == selected.Value && latest == files + 1))
                return Failure(N.FileMissing, await Extension(file, selected));

            return await OpenFile(file, selected, A(N.One));
        }
        // Before the first wrap the index may omit the live file.
        if (latest == files + 1) return await OpenFile(file, I(1), I(1));
        if (files.IsZero) throw new ErlangException(ErlangErrorReasons.BadArithmetic);
        var next = (latest + 1) % files;
        var first = new Integer(next.IsZero ? files : next);

        return await OpenFile(file, first, first);
    }

    private async ValueTask<Term> Modified(Term path)
    {
        Term info = await File(D.ReadInfo, path);
        if (info is not TupleTerm { Items: [Atom { Name: K.Ok }, var row] }) return Error(info);
        if (row is not TupleTerm record || record.Items.Count != N.FileInfoSize || record.Items[0] is not Atom { Name: K.FileInfo })
            throw new ErlangException(T(A(RawFileStateNames.BadRecord), row));

        return T(A(K.Ok), record.Items[N.Mtime]);
    }

    private async ValueTask<Term> OpenFile(Term file, Term number, Term first)
    {
        Term path = await Extension(file, number);
        var opened = await File(F.Open, path, Term.List(A(K.Raw), A(K.Binary), A(K.Read)));
        if (opened is not TupleTerm { Items: [Atom { Name: K.Ok }, var descriptor] })
            return Failure(D.NotLog, path);
        bool keep = false;
        try
        {
            var read = await File(F.Read, descriptor, I(H.FilePrefix));
            if (read is not TupleTerm { Items: [Atom { Name: K.Ok }, var header] }
                || await Call(D.Module, D.IsHead, header) is Atom { Name: D.No })
                return Failure(D.NotLog, path);
            Term result = await Modified(path);
            if (result is not TupleTerm { Items: [Atom { Name: K.Ok }, var modified] })
                return FileError(path, result);
            var reader = new Reader(
                descriptor,
                A(F.Start),
                file,
                number,
                modified,
                first
            );
            var reply = T(A(K.Ok), reader.Encode());
            keep = true;

            return reply;
        }
        finally
        {
            if (!keep) _ = await File(F.Close, descriptor);
        }
    }

    private static Term FileError(Term path, Term reply)
        => reply is TupleTerm { Items: [Atom { Name: K.Error }, var reason] }
            ? Error(T(A(D.FileError), path, reason)) : throw Choice(reply);
}
