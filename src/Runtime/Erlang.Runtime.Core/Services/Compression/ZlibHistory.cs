// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/zlib.erl and erts/emulator/nifs/common/zlib_nif.c.
// Copyright Ericsson AB 2003-2025, 2017-2026. Copyright Ericsson 2017-2024.
namespace Erlang;

// A circular history holds private bytes across calls and controlling-process
// transfers. Never retain guest slices in a stream owned by another actor.
internal sealed class ZlibHistory(int window)
{
    private readonly byte[] bytes = new byte[1 << window];
    private int cursor;
    private int count;

    internal void Add(ReadOnlySpan<byte> input)
    {
        if (input.Length >= bytes.Length)
        {
            input[^bytes.Length..].CopyTo(bytes);
            cursor = 0;
            count = bytes.Length;

            return;
        }
        int first = Math.Min(input.Length, bytes.Length - cursor);
        input[..first].CopyTo(bytes.AsSpan(cursor));
        input[first..].CopyTo(bytes);
        cursor = (cursor + input.Length) % bytes.Length;
        count = Math.Min(count + input.Length, bytes.Length);
    }

    internal byte Previous(int distance)
    {
        if (distance < 1 || distance > count) throw new InvalidDataException();
        int index = cursor - distance;

        return bytes[index < 0 ? index + bytes.Length : index];
    }

    internal void Clear()
    {
        count = 0;
        cursor = 0;
    }

    internal byte[] Snapshot()
    {
        if (count < bytes.Length) return bytes.AsSpan(0, count).ToArray();
        var result = new byte[count];
        bytes.AsSpan(cursor).CopyTo(result);
        bytes.AsSpan(0, cursor).CopyTo(result.AsSpan(count - cursor));

        return result;
    }
}
