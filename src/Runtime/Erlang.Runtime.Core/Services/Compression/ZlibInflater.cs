// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/zlib.erl and erts/emulator/nifs/common/zlib_nif.c.
// Copyright Ericsson AB 2003-2025, 2017-2026. Copyright Ericsson 2017-2024.
using static Erlang.ZlibFormat;
using static Erlang.ZlibNames;
using P = Erlang.ZlibMemberPhase;

namespace Erlang;

internal sealed partial class ZlibInflater
{
    private readonly int bits;
    private readonly string eos;
    private readonly ZlibInput input;
    private ZlibHistory history;
    private ZlibDecoder? decoder;
    private P phase;
    private bool gzip;
    private uint checksum;
    private uint size;
    private uint requiredDictionary;
    private bool hasDictionary;

    internal ZlibInflater(int bits, string eos, ZlibInput input)
    {
        int width = bits < 0 ? -bits : bits & WindowMask;
        if (width is > 0 and < MinimumWindow) throw new ErlangException(StreamError);
        this.bits = bits;
        this.eos = eos;
        this.input = input;
        history = new ZlibHistory(width == 0 ? DefaultWindow : width);
        Reset();
    }

    internal bool Finished => phase == P.Finished;

    internal void Reset()
    {
        decoder = null;
        phase = bits < 0 ? P.Payload : P.Prefix;
        at = 0;
        extra = 0;
        gzip = false;
        size = 0;
        checksum = 0;
        requiredDictionary = 0;
        hasDictionary = false;
        history.Clear();
    }

    internal byte[] Dictionary => history.Snapshot();

    internal void SetDictionary(byte[] dictionary)
    {
        if (phase == P.Dictionary)
        {
            if (ErlangChecksums.Adler(1, dictionary) != requiredDictionary)
                throw new ErlangException(DataError);
            hasDictionary = true;
        }
        else if (bits >= 0)
        {
            throw new ErlangException(StreamError);
        }
        history.Add(dictionary);
    }

    private bool ReadPayload(Span<byte> result, ref int length)
    {
        decoder ??= new ZlibDecoder(input);
        try
        {
            return decoder.Expand(history, result, ref length);
        }
        finally
        {
            var segment = result[..length];
            if (gzip)
            {
                checksum = ErlangChecksums.Crc(checksum, segment);
                size = unchecked(size + (uint)length);
            }
            else if (bits >= 0)
            {
                checksum = ErlangChecksums.Adler(checksum, segment);
            }
        }
    }

    internal (byte[] Bytes, bool More, uint? Dictionary) Decode()
    {
        if (Finished && input.Count > 0)
        {
            switch (eos)
            {
                case Error:
                    throw new ErlangException(DataError);
                case Cut:
                    input.Clear();
                    break;
                case ZlibNames.Reset:
                    Reset();
                    break;
            }
        }
        if (phase == P.Dictionary && hasDictionary) phase = P.Payload;
        var result = new byte[InflateOutputChunk];
        int length = 0;
        long pending = input.Count;
        do
        {
            long before = input.Count;
            input.NextVector();
            int used = DecodeVector(result.AsSpan(length));
            if (used == 0 && input.Count == before && input.Count != 0)
                throw new ErlangException(DataError);
            length += used;
        }
        while (!Finished && phase != P.Dictionary && input.Count > 0
            && pending - input.Count < InputChunk && length < InflateOutputChunk);
        bool more = input.Count != 0 || length == InflateOutputChunk;
        Array.Resize(ref result, length);

        return (result, more, more && phase == P.Dictionary ? requiredDictionary : null);
    }

    private int DecodeVector(Span<byte> result)
    {
        int length = 0;
        try
        {
            while (!Finished && phase != P.Dictionary)
            {
                if (phase == P.Trailer)
                {
                    ReadTrailer();
                }
                else if (phase == P.Payload)
                {
                    if (!ReadPayload(result, ref length)) break;
                    phase = bits < 0 ? P.Finished : P.Trailer;
                }
                else
                {
                    ReadHeader();
                }
            }
        }
        catch (EndOfStreamException)
        {
            // A full input timeslice or missing bytes suspend the stream.
            // inflateEnd/1 distinguishes suspension from a complete member.
        }
        catch (InvalidDataException)
        {
            phase = P.Invalid;
            throw new ErlangException(DataError);
        }
        // inflate.c resets the output counter at CHECK before updating
        // the window. Bytes returned together with a complete checksum
        // therefore do not appear in inflateGetDictionary/1.
        bool checkedFrame = bits >= 0 && (Finished || phase == P.Trailer && at >= ZlibTrailerSize);
        if (!checkedFrame) history.Add(result[..length]);

        return length;
    }
}
