// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/zlib.erl and erts/emulator/nifs/common/zlib_nif.c.
// Copyright Ericsson AB 2003-2025, 2017-2026. Copyright Ericsson 2017-2024.
using static Erlang.ZlibFormat;

namespace Erlang;

internal sealed class ZlibOutput(ZlibOutput? previous = null)
{
    private readonly List<byte[]> blocks = [];
    private readonly ZlibOutput? progress = previous;
    private long length;
    private byte[] carry = [];

    internal void Append(byte[] bytes)
    {
        if (bytes.Length == 0) return;
        length += bytes.Length;
        if (length > int.MaxValue / ByteBits)
            throw new ErlangException(ErlangErrorReasons.SystemLimit);
        blocks.Add(bytes);
    }

    // A full deflate_nif output buffer suspends the codec. Its remaining
    // bytes precede the output produced by the next input timeslice.
    internal void AppendDeflated(byte[] bytes, bool last)
    {
        if (carry.Length != 0)
        {
            bytes = [.. carry, .. bytes];
            carry = [];
        }
        int offset = 0;
        while (bytes.Length - offset >= DeflateOutputChunk)
        {
            Append(bytes.AsSpan(offset, DeflateOutputChunk).ToArray());
            offset += DeflateOutputChunk;
        }
        if (offset == bytes.Length) return;
        var tail = offset == 0 ? bytes : bytes[offset..];
        if (offset == 0 || last) Append(tail);
        else carry = tail;
    }

    internal byte[] Flatten()
    {
        if (blocks.Count == 1) return blocks[0];
        var result = new byte[(int)length];
        int index = 0;
        foreach (var block in blocks)
        {
            block.CopyTo(result, index);
            index += block.Length;
        }

        return result;
    }

    internal Term List()
    {
        // deflateParams/3 stashes a whole previous iolist. The next
        // deflate/3 appends the new list as one element, except singletons.
        var pending = new Stack<ZlibOutput>();
        for (ZlibOutput? step = this; step != null; step = step.progress)
            pending.Push(step);
        Term result = Nil.Value;
        while (pending.TryPop(out var step))
        {
            Term current = Nil.Value;
            foreach (var block in step.blocks)
            {
                var binary = BitString.FromOwnedBytes(block);
                current = current is Nil ? Term.List(binary) : Term.List(current, binary);
            }
            if (result is Nil) result = current;
            else if (current is Cons list)
                result = Term.List(result, list.Tail is Nil ? list.Head : list);
        }

        return result;
    }
}
