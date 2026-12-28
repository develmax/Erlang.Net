// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/zlib.erl and erts/emulator/nifs/common/zlib_nif.c.
// Copyright Ericsson AB 2003-2025, 2017-2026. Copyright Ericsson 2017-2024.
using static Erlang.ZlibFormat;
using static Erlang.ZlibNames;

namespace Erlang;

internal sealed class ZlibResource(ulong ownerId) : IDisposable
{
    private readonly ZlibInput input = new();
    private ZlibDeflater? deflater;
    private ZlibInflater? inflater;
    private ZlibOutput? progress;
    private ulong owner = ownerId;
    private bool closed;

    internal object Gate { get; } = new();

    internal void RequireOwner(Pid process)
    {
        if (owner != process.Id) throw new ErlangException(WrongProcess);
    }

    internal void Transfer(Pid process) => owner = process.Id;

    private void CheckAvailable()
    {
        if (closed || deflater != null || inflater != null)
            throw new ErlangException(AlreadyInitialized);
    }

    internal void BeginCompression(
        int level,
        int window,
        int memory,
        ZlibStrategy strategy
    )
    {
        CheckAvailable();
        deflater = new ZlibDeflater(
            level,
            window,
            memory,
            strategy
        );
    }

    internal void BeginInflation(int window, string behavior)
    {
        CheckAvailable();
        inflater = new ZlibInflater(window, behavior, input);
    }

    internal ZlibInflater Inflater => inflater ?? throw new ErlangException(Uninitialized);
    internal ZlibDeflater Deflater => deflater ?? throw new ErlangException(Uninitialized);

    internal void Enqueue(byte[] bytes)
    {
        if (bytes.Length != 0 && deflater == null && inflater == null)
            throw new ErlangException(Uninitialized);
        input.Enqueue(bytes);
    }

    internal void ResetCompression()
    {
        Deflater.Reset();
        input.Clear();
        progress = null;
    }

    internal void ResetInflation()
    {
        Inflater.Reset();
        input.Clear();
    }

    internal void ChangeParameters(int level, ZlibStrategy strategy, CancellationToken cancellation)
    {
        progress = Encode(SyncFlush, cancellation, RestoreProgress());
        Deflater.SetParameters(level, strategy);
    }

    internal ZlibOutput? RestoreProgress()
    {
        var previous = progress;
        progress = null;

        return previous;
    }

    internal ZlibOutput Encode(string flush, CancellationToken cancellation, ZlibOutput? previous = null)
    {
        var writer = Deflater;
        var output = new ZlibOutput(previous);
        if (writer.Finished && input.Count != 0) throw new ErlangException(StreamError);
        do
        {
            cancellation.ThrowIfCancellationRequested();
            var data = input.DrainBlock();
            output.AppendDeflated(writer.Encode(data, input.Count == 0 ? flush : NoFlush), input.Count == 0);
        }
        while (input.Count > 0);

        return output;
    }

    internal ZlibOutput Decode(CancellationToken cancellation, out uint? dictionary)
    {
        var reader = Inflater;
        var output = new ZlibOutput();
        while (true)
        {
            cancellation.ThrowIfCancellationRequested();
            var (bytes, more, required) = reader.Decode();
            if (required.HasValue)
            {
                dictionary = required;
                var last = new ZlibOutput();
                last.Append(bytes);

                return last;
            }
            output.Append(bytes);
            if (!more)
            {
                dictionary = null;

                return output;
            }
        }
    }

    internal void EndCompression()
    {
        bool incomplete = Deflater.Incomplete || input.Count != 0;
        End();
        if (incomplete) throw new ErlangException(DataError);
    }

    internal void EndInflation()
    {
        bool incomplete = !Inflater.Finished || input.Count != 0;
        End();
        if (incomplete) throw new ErlangException(DataError);
    }

    private void End()
    {
        deflater?.Dispose();
        deflater = null;
        inflater = null;
        progress = null;
        input.Clear();
    }

    internal void CloseStream()
    {
        if (closed) throw new ErlangException(Uninitialized);
        Dispose();
    }

    public void Dispose()
    {
        lock (Gate)
        {
            if (closed) return;
            closed = true;
            End();
        }
    }
}
