// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/zip.erl and include/zip.hrl.
// Copyright Ericsson AB 2006-2026. See licenses/OTP-LICENSE.txt.
using F = Erlang.LocalFileNames;
using N = Erlang.ZipNames;
using Z = Erlang.ZlibNames;
using static Erlang.ZipLayout;

namespace Erlang;

internal sealed partial class ZipModule
{
    internal async ValueTask<Term> Callback(
        string function,
        IReadOnlyList<Term> captured,
        IReadOnlyList<Term> args
    )
    {
        using var tail = context.EnterSourceTailCall(N.Module, function);
        switch (function)
        {
            case N.Server:
                return await Server((Pid)captured[0]);
            case N.Input or N.Disk:
                return await Device(function == N.Input, args[0], args[1]);
            case N.GetInfo:
                return captured[0];
            case N.GetEmpty:
                return new BitString([]);
            case N.GetBin:
                return await GetBin((Pid)captured[0], captured[1]);
            case N.SetLater:
                return await Apply(captured[0], MetadataCommand(captured[2], captured[1]), args[0]);
            case N.All:
                return Boolean(true);
            case N.Silent:
                return Ok;
            case N.Feedback or N.WriteFeedback:
                return await Feedback(args[0], function == N.WriteFeedback);
            case N.Both:
                var accepted = await Apply(captured[0], args[0]);

                return accepted switch
                {
                    Atom { Name: N.True } => await Apply(captured[1], args[0]),
                    Atom { Name: N.False } => accepted,
                    _ => throw Error(
                        N.Both,
                        3,
                        1035,
                        Term.Tuple(Term.A(F.Bad), accepted)
                    )
                };
            case N.FilterFile or N.FileInList or N.KeepFile:
                if (args[0] is not TupleTerm { Items: [var file, _, var cwd] })
                    throw Clause(function, function == N.FilterFile ? 911 : function == N.FileInList ? 915 : 919, args[0]);
                if (function == N.FilterFile) return await Apply(captured[0], file);
                if (file is not TupleTerm { Items: [Atom { Name: N.Header }, var name, _, _, _, _] }) return Boolean(false);
                if (function == N.FileInList) return await Lists(N.Member, name, captured[0]);
                var path = await WithCwd(cwd, name);

                return Boolean(!IsTrue(await Call(FilelibLibraryNames.Module, N.IsFile, path))
                    && !IsTrue(await Call(FilelibLibraryNames.Module, N.IsDir, path)));
            default:
                return await RawIterator(function, args);
        }
    }

    private async ValueTask<Term> RawIterator(string function, IReadOnlyList<Term> args)
    {
        bool names = function == N.RawNames;
        if (args[0] is TupleTerm { Items: [Atom { Name: N.End }, ..] })
            return names ? args[4] : Term.List(Comment(args[2]));
        if (args[0] is not TupleTerm { Items: [Atom { Name: N.Central }, ..], Items.Count: 23 } header)
            throw Clause(function, names ? 1469 : 2186, args.ToArray());
        if (names) return new Cons(args[1], args[4]);
        var fields = header.Items;
        var entry = new Header
        {
            Time = (int)Number(fields[4]),
            Date = (int)Number(fields[5]),
            Compressed = Number(fields[7]),
            Original = Number(fields[8]),
            ModifiedTime = fields[9],
            AccessedTime = fields[10],
            CreatedTime = fields[11],
            Uid = fields[12],
            Gid = fields[13],
            Unix = fields[15].Equals(new BitString(System.Text.Encoding.ASCII.GetBytes(N.Unix))),
            Attributes = (uint)Number(fields[21]),
            Offset = Number(fields[22])
        };

        return new Cons(await PublicEntry(entry, args[1], args[2]), args[4]);
    }
}
