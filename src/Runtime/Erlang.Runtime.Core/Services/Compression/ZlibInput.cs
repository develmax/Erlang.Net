// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/zlib.erl and erts/emulator/nifs/common/zlib_nif.c.
// Copyright Ericsson AB 2003-2025, 2017-2026. Copyright Ericsson 2017-2024.
using static Erlang.ZlibFormat;

namespace Erlang;

// Keep queued input in detached segments. Each codec call has an OTP
// timeslice. An empty queue and a completed member are distinct states.
internal sealed class ZlibInput
{
    private readonly Queue<byte[]> pending = [];
    private int offset;
    private int budget;

    internal long Count { get; private set; }

    internal void Enqueue(byte[] data)
    {
        if (data.Length == 0) return;
        pending.Enqueue(data);
        Count += data.Length;
    }

    internal void NextVector()
        => budget = pending.Count == 0 ? 0 : Math.Min(InputChunk, pending.Peek().Length - offset);

    internal void Clear()
    {
        pending.Clear();
        Count = 0;
        offset = 0;
        budget = 0;
    }

    internal byte[] DrainBlock()
    {
        // Each vector is individually capped. The last vector of a slice
        // can take its total beyond InputChunk (zlib_flush_queue).
        int length = 0;
        foreach (var block in pending)
        {
            length += Math.Min(InputChunk, block.Length - (length == 0 ? offset : 0));
            if (length >= InputChunk) break;
        }
        byte[] result = new byte[length];
        int at = 0;
        while (at < result.Length)
        {
            byte[] data = pending.Peek();
            int count = Math.Min(data.Length - offset, result.Length - at);
            data.AsSpan(offset, count).CopyTo(result.AsSpan(at));
            offset += count;
            at += count;
            Count -= count;
            if (offset == data.Length)
            {
                pending.Dequeue();
                offset = 0;
            }
        }

        return result;
    }

    internal byte Take()
    {
        if (budget == 0 || Count == 0) throw new EndOfStreamException();
        byte[] current = pending.Peek();
        byte value = current[offset++];
        budget--;
        Count--;
        if (offset == current.Length)
        {
            pending.Dequeue();
            offset = 0;
        }

        return value;
    }
}
