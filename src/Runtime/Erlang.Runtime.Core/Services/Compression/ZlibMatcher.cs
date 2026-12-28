// SPDX-License-Identifier: Zlib
// Altered C# implementation based on zlib 1.3.2 in OTP-29.2.1.
// Copyright (C) 1995-2026 Jean-loup Gailly and Mark Adler.
// See licenses/ZLIB-LICENSE.txt for the original notice.
using static Erlang.ZlibCoding;

namespace Erlang;

// The two-window buffer and the bounded hash chains follow the match search
// in zlib's deflate.c. A small amount of lookahead is kept between calls.
internal sealed class ZlibMatcher
{
    private readonly int width;
    private readonly int shift;
    private readonly int maximumDistance;
    private readonly byte[] window;
    private readonly int[] head;
    private readonly int[] previous;
    private readonly ZlibBlockWriter writer;
    private readonly int minimumStored;
    private readonly int maximumStored;
    private int position;
    private int remaining;
    private int block;
    private int pendingInsert;
    private int matchStart;
    private int matchLength;
    private bool deferred;

    internal ZlibMatcher(MemoryStream output, int windowBits, int memory)
    {
        width = 1 << windowBits;
        maximumDistance = width - Lookahead;
        shift = (memory + HistoryHashOffset + MinimumMatch - 1) / MinimumMatch;
        window = new byte[width * 2];
        head = new int[1 << (memory + HistoryHashOffset)];
        previous = new int[width];
        writer = new ZlibBlockWriter(output, memory);
        maximumStored = Math.Min(DeflateFormat.StoredLengthMask, (1 << (memory + PendingLengthOffset)) - ZlibFormat.StoredBlockHeader);
        minimumStored = Math.Min(width, maximumStored);
        Reset();
    }

    internal bool HasInput => remaining != 0;

    internal void Reset()
    {
        position = 0;
        remaining = 0;
        block = 0;
        pendingInsert = 0;
        matchStart = 0;
        matchLength = MinimumMatch - 1;
        deferred = false;
        Array.Clear(head);
        Array.Clear(previous);
        writer.Reset();
    }

    private void Slide()
    {
        Array.Copy(
            window,
            width,
            window,
            0,
            position + remaining - width
        );
        position -= width;
        matchStart -= width;
        block -= width;
        pendingInsert = Math.Min(pendingInsert, position);
        for (int index = 0; index < head.Length; index++)
        {
            head[index] = Math.Max(0, head[index] - width);
        }
        for (int index = 0; index < previous.Length; index++)
        {
            previous[index] = Math.Max(0, previous[index] - width);
        }
    }

    private int Insert(int start)
    {
        int hash = ((window[start] << shift) ^ window[start + 1]) << shift ^ window[start + MinimumMatch - 1];
        hash &= head.Length - 1;
        int prior = head[hash];
        previous[start & (width - 1)] = prior;
        head[hash] = start;

        return prior;
    }

    private void CompleteInsertions()
    {
        while (pendingInsert > 0 && remaining + pendingInsert >= MinimumMatch)
        {
            Insert(position - pendingInsert);
            pendingInsert--;
        }
    }

    internal void SetDictionary(ReadOnlySpan<byte> data, bool raw)
    {
        if (data.Length >= width)
        {
            if (raw) Reset();
            data = data[^width..];
        }
        while (!data.IsEmpty)
        {
            if (position >= width + maximumDistance) Slide();
            int take = Math.Min(data.Length, window.Length - position);
            data[..take].CopyTo(window.AsSpan(position));
            data = data[take..];
            remaining = take;
            CompleteInsertions();
            while (remaining >= MinimumMatch)
            {
                Insert(position++);
                remaining--;
            }
            pendingInsert = remaining;
            position += remaining;
            remaining = 0;
            block = position;
        }
        matchLength = MinimumMatch - 1;
        deferred = false;
    }

    private int Longest(int candidate, int previousLength, int level)
    {
        int minimum = Math.Max(position - maximumDistance, 0);
        int best = previousLength;
        var (good, _, nice, chain) = Search[level];
        if (best >= good) chain >>= MatchPruningShift;
        int maximum = Math.Min(remaining, MaximumMatch);
        nice = Math.Min(nice, remaining);
        while (chain-- > 0 && best < maximum)
        {
            if (window[candidate + best] == window[position + best] && window[candidate] == window[position])
            {
                int count = 1;
                while (count < maximum && window[candidate + count] == window[position + count])
                    count++;
                if (count > best)
                {
                    matchStart = candidate;
                    best = count;
                    if (count >= nice) break;
                }
            }
            candidate = previous[candidate & (width - 1)];
            if (candidate <= minimum) break;
        }

        return Math.Min(best, remaining);
    }

    private void EmitBlock(bool last)
    {
        writer.WriteBlock(block < 0 ? default : window.AsSpan(block, position - block), block >= 0, last);
        block = position;
    }

    private void Fast(int level)
    {
        int candidate = remaining < MinimumMatch ? 0 : Insert(position);
        int length = candidate != 0 && position - candidate <= maximumDistance
            ? Longest(candidate, MinimumMatch - 1, level) : 0;
        if (length < MinimumMatch)
        {
            writer.Literal(window[position++]);
            remaining--;

            return;
        }
        writer.Match(length, position - matchStart);
        remaining -= length;
        if (length <= Search[level].Lazy && remaining >= MinimumMatch)
        {
            for (int next = position + 1; next < position + length; next++) Insert(next);
        }
        position += length;
    }

    private void Slow(int level, bool filtered)
    {
        int candidate = remaining < MinimumMatch ? 0 : Insert(position);
        int oldLength = matchLength;
        int oldStart = matchStart;
        matchLength = MinimumMatch - 1;
        if (candidate != 0 && oldLength < Search[level].Lazy && position - candidate <= maximumDistance)
        {
            matchLength = Longest(candidate, oldLength, level);
            if (matchLength <= FilterThreshold && (filtered || matchLength == MinimumMatch && position - matchStart > LongMatchDistance))
                matchLength = MinimumMatch - 1;
        }
        if (oldLength >= MinimumMatch && matchLength <= oldLength)
        {
            writer.Match(oldLength, position - 1 - oldStart);
            int beyond = position + oldLength - 1;
            int last = position + remaining - MinimumMatch;
            for (int next = position + 1; next < beyond && next <= last; next++)
                Insert(next);
            remaining -= oldLength - 1;
            position = beyond;
            deferred = false;
            matchLength = MinimumMatch - 1;

            return;
        }
        if (deferred)
        {
            writer.Literal(window[position - 1]);
            if (writer.Full) EmitBlock(false);
        }
        deferred = true;
        position++;
        remaining--;
    }

    private void RunLength()
    {
        int length = 0;
        if (remaining >= MinimumMatch && position > 0)
        {
            byte value = window[position - 1];
            while (length < MaximumMatch && length < remaining && window[position + length] == value)
                length++;
        }
        if (length >= MinimumMatch)
        {
            writer.Match(length, 1);
            position += length;
            remaining -= length;
        }
        else
        {
            writer.Literal(window[position++]);
            remaining--;
        }
    }

    private void Stored(ReadOnlySpan<byte> data, bool flush, bool last)
    {
        while (!data.IsEmpty)
        {
            if (position == window.Length) Slide();
            int take = Math.Min(data.Length, window.Length - position);
            data[..take].CopyTo(window.AsSpan(position));
            data = data[take..];
            position += take;
            pendingInsert = Math.Min(width, pendingInsert + take);
            while (position - block >= minimumStored)
            {
                int length = Math.Min(maximumStored, position - block);
                writer.Stored(window.AsSpan(block, length), false);
                block += length;
            }
        }
        if (flush && (last || position > block))
        {
            writer.Stored(window.AsSpan(block, position - block), last);
            block = position;
        }
    }

    internal void Feed(
        ReadOnlySpan<byte> data,
        int level,
        ZlibStrategy strategy,
        bool flush,
        bool last
    )
    {
        if (level == ZlibFormat.Store)
        {
            Stored(data, flush, last);

            return;
        }
        int required = strategy switch
        {
            ZlibStrategy.HuffmanOnly => 1,
            ZlibStrategy.RunLengthEncoding => MaximumMatch + 1,
            _ => Lookahead
        };
        while (true)
        {
            if (remaining < required)
            {
                if (position >= width + maximumDistance) Slide();
                if (!data.IsEmpty)
                {
                    int take = Math.Min(data.Length, window.Length - position - remaining);
                    data[..take].CopyTo(window.AsSpan(position + remaining));
                    data = data[take..];
                    remaining += take;
                    CompleteInsertions();
                }
                if (remaining < required && !flush && data.IsEmpty) return;
                if (remaining == 0) break;
            }
            switch (strategy)
            {
                case ZlibStrategy.HuffmanOnly:
                    writer.Literal(window[position++]);
                    remaining--;
                    break;
                case ZlibStrategy.RunLengthEncoding:
                    RunLength();
                    break;
                default:
                    if (level <= LastFastLevel) Fast(level);
                    else Slow(level, strategy == ZlibStrategy.Filtered);
                    break;
            }
            if (writer.Full) EmitBlock(false);
        }
        if (deferred)
        {
            writer.Literal(window[position - 1]);
            deferred = false;
        }
        pendingInsert = strategy is ZlibStrategy.HuffmanOnly or ZlibStrategy.RunLengthEncoding
            ? 0 : Math.Min(position, MinimumMatch - 1);
        if (last || !writer.Empty) EmitBlock(last);
    }

    internal void Flush(bool full)
    {
        writer.Stored([], false);
        if (full) Reset();
    }
}
