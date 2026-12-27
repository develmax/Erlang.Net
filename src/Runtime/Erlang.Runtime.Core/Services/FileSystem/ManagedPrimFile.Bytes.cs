// SPDX-License-Identifier: Apache-2.0
// OTP-29.2.1 prim_file.erl read_1/5, read_line_1/4 and positioned operations.
using System.Numerics;
using static Erlang.LocalFileNames;

namespace Erlang;

internal sealed partial class ManagedPrimFile
{
    private async ValueTask<long> Size(Term buffer)
        => (long)((Integer)await BufferCall(PrimBufferBuiltinNames.Size, buffer)).Value;

    private async ValueTask<Term> ReadBytes(DescriptorData data, Term requested)
    {
        if (data.Buffer is not { } buffer) return Failure(BadDescriptor);
        long buffered = await Size(buffer);
        if (requested is not Integer count)
            throw new ErlangException(ErlangErrorReasons.BadArithmetic);
        if (buffered >= count.Value)
            return Success(await BufferCall(Read, buffer, requested));
        Term? previous = buffered == 0 ? null : await BufferCall(Read, buffer, Term.I(buffered));
        if (data.Ahead is not Integer ahead)
            throw new ErlangException(ErlangErrorReasons.BadArithmetic);
        BigInteger needed = count.Value - buffered;
        BigInteger total = needed + ahead.Value;
        if (total < 0 || total > long.MaxValue) return Failure(Invalid);
        if (total > int.MaxValue / BitStringLayout.BitsPerByte)
            return Failure(PrimFileWindowsNames.NoMemory);
        Term read = Storage(PrimFileBuiltinNames.Read, data.Handle, new Integer(total));
        if (read is not TupleTerm { Items: [Atom { Name: Ok }, BitString input] })
            return read is Atom { Name: Eof } && previous != null ? Success(previous) : read;
        Term result = input;
        if (input.BitLength / BitStringLayout.BitsPerByte > needed)
        {
            var pair = (TupleTerm)ErlangIoData.Split(input, new Integer(needed));
            result = pair.Items[0];
            _ = await BufferCall(Write, buffer, Term.List(pair.Items[1]));
        }

        return Success(previous == null ? result : ErlangIoData.Flatten(Term.List(previous, result), false, true));
    }

    private async ValueTask<Term> ReadNextLine(DescriptorData data)
    {
        if (data.Buffer is not { } buffer) return Failure(BadDescriptor);
        for (; ; )
        {
            var match = await BufferCall(PrimBufferBuiltinNames.Find, buffer, Term.I('\n'));
            if (match is TupleTerm { Items: [Atom { Name: Ok }, Integer lf] })
            {
                var line = (BitString)await BufferCall(Read, buffer, new Integer(lf.Value + 1));
                int index = (int)lf.Value;
                if (index == 0 || line.ByteSpan[index - 1] != '\r') return Success(line);
                byte[] bytes = line.ByteSpan[..index].ToArray();
                bytes[^1] = (byte)'\n';

                return Success(BitString.FromOwnedBytes(bytes));
            }
            if (data.Ahead is not Integer ahead) return Failure(Bad);
            if (ahead.Value > int.MaxValue / BitStringLayout.BitsPerByte)
                return Failure(PrimFileWindowsNames.NoMemory);
            Term read = Storage(PrimFileBuiltinNames.Read, data.Handle, new Integer(BigInteger.Max(LineBlock, ahead.Value)));
            if (read is TupleTerm { Items: [Atom { Name: Ok }, var input] })
            {
                _ = await BufferCall(Write, buffer, Term.List(input));
                continue;
            }
            if (read is Atom { Name: Eof } && await Size(buffer) is > 0 and var size)
                return Success(await BufferCall(Read, buffer, Term.I(size)));

            return read;
        }
    }

    private async ValueTask<Term> Position(DescriptorData data, Term location)
    {
        Term marker = Term.A(PrimFileBuiltinNames.Beginning);
        Term offset = location;
        if (location is TupleTerm { Items: [var mark, var distance] })
        {
            marker = mark;
            offset = distance;
        }
        else if (location is Atom { Name: PrimFileBuiltinNames.Beginning or PrimFileBuiltinNames.Current or Eof })
        {
            marker = location;
            offset = Term.I(0);
        }
        if (data.Buffer is { } buffer)
        {
            if (marker is Atom { Name: PrimFileBuiltinNames.Current })
            {
                // A non-number fails before the buffer is wiped. A floating
                // point offset reaches the seek primitive after the wipe.
                offset = ErlangOperatorValues.Binary(
                    ErlangOperators.Minus,
                    offset,
                    Term.I(await Size(buffer)),
                    context
                );
            }
            _ = await BufferCall(Wipe, buffer);
        }
        // seek_nif_impl validates the offset as a Sint64 and then the origin.
        // Both failures become {error,badarg} in prim_file:position/2.
        if (offset is not Integer number || number.Value > long.MaxValue || number.Value < long.MinValue
            || marker is not Atom { Name: PrimFileBuiltinNames.Beginning or PrimFileBuiltinNames.Current or Eof })
            return Failure(Bad);

        return Storage(
            PrimFileBuiltinNames.Seek,
            data.Handle,
            marker,
            offset
        );
    }

    private async ValueTask<Term> Positioned(DescriptorData data, bool write, IReadOnlyList<Term> args)
    {
        Term Apply(Term offset, Term value)
        {
            if (offset is not Integer at || !write && value is not Integer)
                return Failure(Bad);
            if (at.Value < 0 || at.Value > long.MaxValue) return Failure(Invalid);
            if (value is Integer count && !write)
            {
                if (count.Value < 0 || count.Value > long.MaxValue) return Failure(Invalid);
                if (count.Value > int.MaxValue / BitStringLayout.BitsPerByte)
                    return Failure(PrimFileWindowsNames.NoMemory);
            }

            return Storage(
                write ? PrimFileBuiltinNames.Pwrite : PrimFileBuiltinNames.Pread,
                data.Handle,
                offset,
                value
            );
        }
        if (args.Count == 3)
        {
            var payload = write ? ErlangIoData.Iovec(args[2]) : args[2];
            if (write && data.Buffer is { } buffer) _ = await BufferCall(Wipe, buffer);

            return Apply(args[1], payload);
        }
        if (write && data.Buffer is { } cache) _ = await BufferCall(Wipe, cache);
        var results = new List<Term>();
        int completed = 0;
        Term rest = args[1];
        while (rest is Cons { Head: TupleTerm { Items: [var offset, var value] } } cell)
        {
            var result = Apply(offset, write ? ErlangIoData.Iovec(value) : value);
            if (result is TupleTerm { Items: [Atom { Name: Error }, var reason] })
                return write && reason is not Atom { Name: Bad }
                    ? Term.Tuple(Term.A(Error), Term.Tuple(Term.I(completed), reason)) : result;
            if (!write) results.Add(result is TupleTerm { Items: [_, var bytes] } ? bytes : result);
            completed++;
            rest = cell.Tail;
        }
        if (rest is not Nil) throw new ErlangException(ErlangErrorReasons.FunctionClause);

        return write ? Term.A(Ok) : Success(Cons.From(results));
    }
}
