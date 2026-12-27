// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/kernel/src/raw_file_io_delayed.erl.
// Copyright Ericsson AB 2017-2025. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using static Erlang.DelayedFileNames;
using static Erlang.RawFileStateNames;
using F = Erlang.LocalFileNames;
using B = Erlang.PrimBufferBuiltinNames;

namespace Erlang;

internal sealed partial class RawFileIoDelayed
{
    private Term Data(Term descriptor)
    {
        if (descriptor is not TupleTerm { Items: [Atom { Name: F.Descriptor }, _, var data] })
            throw new ErlangException(ErlangErrorReasons.FunctionClause);
        if (!context.Self.Equals(Get(data, F.Owner)))
            throw new ErlangException(F.NotOwner);

        return data;
    }

    protected override Term Server(Term descriptor) => Get(Data(descriptor), PidKey);

    protected override async ValueTask<Term> Enqueue(Term descriptor, Term vector)
    {
        if (vector is Nil) return Term.A(F.Ok);
        var data = Data(descriptor);
        var pid = Get(data, PidKey);
        var buffer = Get(data, BufferKey);
        var size = Get(data, Size);
        while (true)
        {
            var acquired = await Prim(B.Lock, buffer);
            if (acquired is Atom { Name: B.LockAcquired }) break;
            // The worker can be flushing a timeout. Its reply also acts as a
            // barrier after which the owner may retry the buffer lock.
            _ = await Gen(FileProtocol.Call, pid, Term.A(Wait));
            await context.ReduceAsync();
        }

        var used = ((Integer)await Prim(B.Size, buffer)).Value;
        var room = size switch
        {
            Integer limit => limit.Value - used,
            FloatTerm limit when new Integer(used).TryToDouble(out double value) =>
                new BigInteger(Math.Ceiling(limit.Value - value)),
            _ => throw new ErlangException(ErlangErrorReasons.BadArithmetic)
        };
        bool fits = Smaller(vector, room);
        if (fits || used.Sign > 0)
            _ = await Prim(B.Write, buffer, vector);
        var unlocked = await Prim(B.Unlock, buffer);
        if (fits)
        {
            // Additional writes in this batch leave its original timer intact.
            return used.Sign > 0 ? unlocked : await Gen(Cast, pid, Term.A(Reset));
        }

        return await Gen(FileProtocol.Call, pid, used.Sign > 0
            ? Term.A(Synchronous)
            : Term.List(Term.A(F.Write), vector));
    }

    private static bool Smaller(Term vector, BigInteger room)
    {
        while (room.Sign > 0)
        {
            if (vector is Nil) return true;
            if (vector is not Cons { Head: BitString { IsBinary: true } segment } cell)
                throw new ErlangException(ErlangErrorReasons.FunctionClause);
            room -= segment.BitLength / BitStringLayout.BitsPerByte;
            vector = cell.Tail;
        }

        return false;
    }
}
