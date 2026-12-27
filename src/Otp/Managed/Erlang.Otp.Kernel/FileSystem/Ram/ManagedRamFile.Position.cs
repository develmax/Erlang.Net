// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/ram_file.erl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Buffers.Binary;
using static Erlang.RamFileNames;
using F = Erlang.LocalFileNames;
using P = Erlang.RamFileDriverProtocol;
using K = Erlang.FileProtocol;

namespace Erlang;

internal sealed partial class ManagedRamFile
{
    private static BitString Header(byte operation, params int[] fields)
    {
        var buffer = new byte[1 + fields.Length * P.WordBytes];
        buffer[0] = operation;
        for (int i = 0; i < fields.Length; i++)
            BinaryPrimitives.WriteInt32BigEndian(buffer.AsSpan(1 + i * P.WordBytes), fields[i]);

        return BitString.FromOwnedBytes(buffer);
    }

    private static bool Signed(Integer value)
        => value.Value >= int.MinValue && value.Value <= int.MaxValue;

    private async ValueTask<Term> Seek(Term port, Term request)
    {
        var (origin, position) = request switch
        {
            Integer offset => (K.Bof, offset),
            Atom atom => (atom.Name, Term.I(0)),
            TupleTerm { Items: [Atom atom, Integer offset] } => (atom.Name, offset),
            _ => (null, null)
        };
        int direction = origin switch
        {
            K.Bof => P.Beginning,
            K.Cur => P.Current,
            K.Eof => P.End,
            _ => -1
        };
        if (position is null || direction < 0) return Error(F.Bad);
        if (!Signed(position)) return Error(F.Invalid);

        return await Command(port, Header(P.Seek, (int)position.Value, direction));
    }

    private async ValueTask<Term> Hint(Term port, string name, IReadOnlyList<Term> args)
    {
        bool advise = name == F.Advise;
        if (args[1] is not Integer offset || args[2] is not Integer length)
            throw FileSource.Error(
                context,
                name,
                args,
                Term.A(F.Bad),
                advise ? AdviceSegment : AllocationSegment,
                args.Count,
                F.Ram,
                Source
            );
        var buffer = new byte[1 + SignedPair + (advise ? P.WordBytes : 0)];
        buffer[0] = advise ? P.Advise : P.Allocate;
        // The signed binary segments keep the low 64 bits of either integer.
        BinaryPrimitives.WriteUInt64BigEndian(buffer.AsSpan(1), (ulong)(offset.Value & ulong.MaxValue));
        BinaryPrimitives.WriteUInt64BigEndian(buffer.AsSpan(1 + sizeof(long)), (ulong)(length.Value & ulong.MaxValue));
        if (advise)
        {
            int advice = (args[3] as Atom)?.Name switch
            {
                Normal => 0,
                RandomAdvice => 1,
                Sequential => 2,
                WillNeed => 3,
                DontNeed => 4,
                NoReuse => 5,
                _ => -1
            };
            if (advice < 0) return Error(F.Invalid);
            BinaryPrimitives.WriteInt32BigEndian(buffer.AsSpan(1 + SignedPair), advice);
        }

        return await Command(port, BitString.FromOwnedBytes(buffer));
    }
}
