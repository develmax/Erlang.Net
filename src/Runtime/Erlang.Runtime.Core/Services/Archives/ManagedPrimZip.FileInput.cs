// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/prim_zip.erl and zip_internal.hrl.
// Copyright Ericsson AB 2008-2025. See licenses/OTP-LICENSE.txt.
using F = Erlang.LocalFileNames;
using N = Erlang.PrimZipNames;
using static Erlang.PrimZipLayout;

namespace Erlang;

internal sealed partial class ManagedPrimZip
{
    private async ValueTask<Term> FileInput(Term command, Term handle)
    {
        ValueTask<Term> File(string function, params Term[] args) => Call(F.Module, function, args);
        switch (command)
        {
            case TupleTerm { Items: [Atom { Name: N.FileInfo }, var name] }:
                return FileValue(await File(N.ReadMetadata, name));
            case TupleTerm { Items: [Atom { Name: F.Open }, var path, var opts] }:
                Term flags = await Bif(N.Append, opts, Term.List(Term.A(F.Binary)));

                return FileValue(await File(F.Open, path, flags));
            case TupleTerm { Items: [Atom { Name: F.Read }, var length] }:
                return FileBytes(await File(F.Read, handle, length), handle);
            case TupleTerm { Items: [Atom { Name: F.Pread }, var offset, var size] }:
                return FileBytes(await File(
                    F.Pread,
                    handle,
                    offset,
                    size
                ), handle);
            case TupleTerm { Items: [Atom { Name: N.Seek }, var kind, var pos] }:
                _ = FileValue(await File(F.Seek, handle, Term.Tuple(kind, pos)));

                return handle;
            case TupleTerm { Items: [Atom { Name: F.Write }, var bytes] }:
                return FileStatus(await File(F.Write, handle, bytes), handle);
            case TupleTerm { Items: [Atom { Name: F.Pwrite }, var at, var data] }:
                return FileStatus(await File(
                    F.Pwrite,
                    handle,
                    at,
                    data
                ), handle);
            case TupleTerm { Items: [Atom { Name: F.Close }, var filename] }:
                return FileStatus(await File(F.Close, handle), filename);
            case Atom { Name: F.Close }:
                return FileStatus(await File(F.Close, handle), Term.A(F.Ok));
            case TupleTerm { Items: [Atom { Name: N.SetInfo }, var file, var info] }:
                return FileStatus(await File(F.WriteInfo, file, info), handle);
            default:
                throw Clause(
                    N.Disk,
                    DiskLine,
                    command,
                    handle
                );
        }
    }

    private static Term FileStatus(Term result, Term success) => result switch
    {
        Atom { Name: F.Ok } => success,
        TupleTerm { Items: [Atom { Name: F.Error }, var error] } => throw Throw(error),
        _ => throw Choice(result)
    };

    private static Term FileValue(Term result) => result switch
    {
        TupleTerm { Items: [Atom { Name: F.Ok }, var data] } => data,
        TupleTerm { Items: [Atom { Name: F.Error }, var error] } => throw Throw(error),
        _ => throw Choice(result)
    };

    private static Term FileBytes(Term result, Term handle)
        => Term.Tuple(result is Atom { Name: F.Eof } ? result : FileValue(result), handle);
}
