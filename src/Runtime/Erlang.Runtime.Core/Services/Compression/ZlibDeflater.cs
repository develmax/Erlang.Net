// SPDX-License-Identifier: Zlib
// Altered C# implementation based on zlib 1.3.2 in OTP-29.2.1.
// Copyright (C) 1995-2026 Jean-loup Gailly and Mark Adler.
// See licenses/ZLIB-LICENSE.txt for the original notice.
using System.Buffers.Binary;
using static Erlang.ZlibFormat;
using static Erlang.ZlibNames;

namespace Erlang;

internal sealed class ZlibDeflater : IDisposable
{
    private readonly MemoryStream output = new();
    private readonly ZlibMatcher matcher;
    private readonly int window;
    private int level;
    private ZlibStrategy strategy;
    private uint checksum;
    private uint size;
    private bool hasHeader;
    private bool finished;
    private string previousFlush = NoFlush;
    private uint dictionaryChecksum;
    private bool usesDictionary;

    internal ZlibDeflater(
        int level,
        int window,
        int memory,
        ZlibStrategy strategy
    )
    {
        if (window == -MinimumWindow || window is > DefaultWindow and <= GzipFlag + MinimumWindow || window > GzipWindow)
            throw new ErlangException(StreamError);
        this.window = window == MinimumWindow ? ZlibCoding.NormalizedMinimumBits : window;
        matcher = new ZlibMatcher(output, this.window < 0 ? -this.window : this.window & WindowMask, memory);
        SetParameters(level, strategy);
        Reset();
    }

    internal bool Incomplete => hasHeader && !finished;
    internal bool Finished => finished;

    internal void Reset()
    {
        matcher.Reset();
        output.SetLength(0);
        hasHeader = false;
        finished = false;
        previousFlush = NoFlush;
        checksum = window > DefaultWindow ? 0u : 1u;
        size = 0;
        dictionaryChecksum = 1;
        usesDictionary = false;
    }

    internal uint SetDictionary(byte[] dictionary)
    {
        // After finish the native wrapper flag has changed sign. A new
        // dictionary request returns the final data checksum in wrapped modes.
        if (finished) return window < 0 ? ErlangChecksums.Adler(0, dictionary) : checksum;
        if (window > DefaultWindow || hasHeader && window > 0 || matcher.HasInput)
            throw new ErlangException(StreamError);
        matcher.SetDictionary(dictionary, window < 0);
        usesDictionary |= dictionary.Length != 0;
        dictionaryChecksum = ErlangChecksums.Adler(dictionaryChecksum, dictionary);

        return window < 0 ? ErlangChecksums.Adler(0, dictionary) : dictionaryChecksum;
    }

    internal void SetParameters(int newLevel, ZlibStrategy newStrategy)
    {
        level = newLevel;
        strategy = newStrategy;
    }

    private void WriteHeader()
    {
        hasHeader = true;
        bool fastStrategy = strategy is ZlibStrategy.HuffmanOnly or ZlibStrategy.RunLengthEncoding;
        if (window < 0) return;
        if (window > DefaultWindow)
        {
            byte flag = level == BestCompression ? BestFlag : fastStrategy || level <= Fastest ? FastFlag : (byte)0;
            byte platform = OperatingSystem.IsWindows() ? WindowsSystem : UnixSystem;
            output.Write([GzipStart, GzipSecond, DeflateMethod, 0, 0, 0, 0, 0, flag, platform]);

            return;
        }
        int info = fastStrategy || level <= Fastest ? 0 : level < DefaultCompression ? 1 : level == DefaultCompression ? 2 : 3;
        int code = (window - MinimumWindow) << WindowShift | DeflateMethod;
        int header = (code << ByteBits) | (info << LevelShift) | (usesDictionary ? DictionaryFlag : 0);
        header += HeaderCheck - header % HeaderCheck;
        output.WriteByte((byte)(header >> ByteBits));
        output.WriteByte((byte)header);
        if (usesDictionary)
        {
            Span<byte> bytes = stackalloc byte[sizeof(uint)];
            BinaryPrimitives.WriteUInt32BigEndian(bytes, dictionaryChecksum);
            output.Write(bytes);
        }
    }

    private void WriteTrailer()
    {
        if (window < 0) return;
        Span<byte> trailer = stackalloc byte[GzipTrailerSize];
        if (window > DefaultWindow)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(trailer, checksum);
            BinaryPrimitives.WriteUInt32LittleEndian(trailer[sizeof(uint)..], size);
            output.Write(trailer);

            return;
        }
        BinaryPrimitives.WriteUInt32BigEndian(trailer, checksum);
        output.Write(trailer[..ZlibTrailerSize]);
    }

    internal byte[] Encode(ReadOnlySpan<byte> data, string flush)
    {
        if (finished)
        {
            if (data.IsEmpty && flush == Finish) return [];
            throw new ErlangException(StreamError);
        }
        if (!hasHeader) WriteHeader();
        if (!data.IsEmpty)
        {
            if (window > DefaultWindow)
            {
                size = unchecked(size + (uint)data.Length);
                checksum = ErlangChecksums.Crc(checksum, data);
            }
            else if (window > 0)
            {
                checksum = ErlangChecksums.Adler(checksum, data);
            }
            // zlib_flush_queue first processes each vector with Z_NO_FLUSH.
            // Only the empty final call sees the requested flush mode.
            matcher.Feed(
                data,
                level,
                strategy,
                false,
                false
            );
            previousFlush = NoFlush;
        }
        if (flush == Finish)
        {
            matcher.Feed(
                [],
                level,
                strategy,
                true,
                true
            );
            WriteTrailer();
            finished = true;
        }
        else if (flush is SyncFlush or FullFlush && (previousFlush == NoFlush || flush == FullFlush && previousFlush == SyncFlush))
        {
            matcher.Feed(
                [],
                level,
                strategy,
                true,
                false
            );
            matcher.Flush(flush == FullFlush);
        }
        previousFlush = flush;
        var result = output.ToArray();
        output.SetLength(0);

        return result;
    }

    public void Dispose() => output.Dispose();
}
