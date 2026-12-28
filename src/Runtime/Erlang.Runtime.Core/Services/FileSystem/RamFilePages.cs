// SPDX-License-Identifier: Apache-2.0
// OTP-29.2.1 erts/emulator/drivers/common/ram_file_drv.c.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
namespace Erlang;

// File size and the current offset are signed machine words in the driver.
// A seek followed by a zero-byte write may create a very large zero-filled
// gap. Represent absent pages as zeroes and materialize only the reply range.
internal sealed class RamFilePages
{
    private const int Block = 1024;
    private readonly Dictionary<long, byte[]> pages = new();

    internal long Length { get; private set; }

    internal void Clear()
    {
        pages.Clear();
        Length = 0;
    }

    internal void SetLength(long length)
    {
        if (length < Length)
        {
            long boundary = length / Block;
            int used = (int)(length % Block);
            long firstRemoved = used == 0 ? boundary : boundary + 1;
            long[] removed = pages.Keys.Where(page => page >= firstRemoved).ToArray();
            foreach (long page in removed) pages.Remove(page);
            if (used != 0 && pages.TryGetValue(boundary, out var tail))
                tail.AsSpan(used).Clear();
        }
        Length = length;
    }

    internal void Write(long offset, ReadOnlySpan<byte> source)
    {
        long end = checked(offset + source.Length);
        if (!source.IsEmpty)
        {
            // Reserve every absent block before changing visible data. On a
            // failed allocation the old bytes and logical length stay intact.
            List<(long Index, byte[] Data)>? missing = null;
            for (long page = offset / Block; page <= (end - 1) / Block; page++)
                if (!pages.ContainsKey(page))
                    (missing ??= []).Add((page, new byte[Block]));
            if (missing is not null)
            {
                pages.EnsureCapacity(checked(pages.Count + missing.Count));
                foreach (var (index, data) in missing) pages.Add(index, data);
            }
            while (!source.IsEmpty)
            {
                int within = (int)(offset % Block);
                int count = Math.Min(source.Length, Block - within);
                source[..count].CopyTo(pages[offset / Block].AsSpan(within));
                source = source[count..];
                offset += count;
            }
        }
        Length = Math.Max(Length, end);
    }

    internal byte[] Read(long offset, int count)
    {
        var result = new byte[count];
        Span<byte> target = result;
        while (!target.IsEmpty)
        {
            int within = (int)(offset % Block);
            int size = Math.Min(target.Length, Block - within);
            if (pages.TryGetValue(offset / Block, out var page))
                page.AsSpan(within, size).CopyTo(target);
            target = target[size..];
            offset += size;
        }

        return result;
    }
}
