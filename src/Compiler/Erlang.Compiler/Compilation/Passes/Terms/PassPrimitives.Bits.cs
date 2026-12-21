namespace Erlang.Compiler.Passes;

internal static partial class PassPrimitives
{
    private const string BitOptionAll = "all";
    private const string BitOptionBinary = "binary";
    private const string BitOptionCompressed = "compressed";
    private const string BitOptionDeterministic = "deterministic";
    private const string BitOptionInteger = "integer";
    private const string BitOptionMinorVersion = "minor_version";

    private static readonly Expr Placeholder = new Expr.Literal(Nil.Value);

    // Delegate sized, signed, UTF and non-byte-aligned fields to the existing bit syntax implementation.
    public static BitString Segment(
        object t,
        string type,
        object? size,
        int unit,
        string endian,
        bool signed,
        bool text
    )
    {
        if (type == BitOptionBinary && t is BitString b && (size == null || size is BitOptionAll) && b.BitLength % unit == 0)
        {
            return b;
        }

        if (type == BitOptionInteger && !text && t is long n && size == null && unit == 1)
        {
            return new BitString(new byte[] { unchecked((byte)n) });
        }

        try
        {
            var spec = new BitSegment(
                Placeholder,
                null,
                type,
                unit,
                endian,
                signed,
                text
            );

            return BitConstruction.Create([(ToTerm(t), size == null ? null : ToTerm(size), spec)], true);
        }
        catch (ErlangException)
        {
            throw Failure(ErlangErrorReasons.BadArgument);
        }
    }

    public static object BuildBits(BitString[] parts)
    {
        if (parts.Length == 1)
        {
            return parts[0];
        }

        if (parts.All(x => x.IsBinary))
        {
            using var buf = new MemoryStream();
            foreach (var p in parts)
            {
                p.WriteTo(buf);
            }

            return new BitString(buf.GetBuffer().AsSpan(0, (int)buf.Length));
        }

        var spec = new BitSegment(
            Placeholder,
            null,
            BitOptionBinary,
            1
        );

        return BitConstruction.Create(parts.Select(p => ((Term)p, (Term?)null, spec)).ToArray(), true);
    }

    public static IEnumerable<object> BinaryItems(object source, int width)
    {
        if (source is not BitString bits || width <= 0)
        {
            throw Failure(ErlangErrorReasons.BadArgument);
        }

        for (int offset = 0; offset <= bits.BitLength - width; offset += width)
        {
            yield return bits.SliceBits(offset, width);
        }
    }

    public static bool StartBits(out int offset)
    {
        offset = 0;

        return true;
    }

    public static bool ReadBits(
        BitString b,
        ref int offset,
        string type,
        object? size,
        int unit,
        string endian,
        bool signed,
        out object v
    )
    {
        v = Empty;
        var spec = new BitSegment(
            Placeholder,
            size == null ? null : new Expr.Literal(ToTerm(size)),
            type,
            unit,
            endian,
            signed
        );
        var p = new BitPattern([new BitPatternSegment(new Pattern.Variable("Value"), spec)]);
        var env = new Dictionary<string, Term>();
        if (!p.ReadFields(
            b,
            b.ToArray(),
            offset,
            env,
            null,
            null,
            false,
            out var count,
            out var ok
        ) || !ok)
        {
            return false;
        }

        v = ToValue(env["Value"]);
        offset += count;

        return true;
    }

    public static BitString Bits(object o) => o as BitString ?? throw Failure(ErlangErrorReasons.BadArgument);

    public static byte[] Io(object x)
    {
        if (x is BitString b && b.IsBinary)
        {
            return b.ToArray();
        }

        using var bytes = new MemoryStream();

        void Add(object term)
        {
            while (term is Link pair)
            {
                if (pair.Head is long n && (ulong)n <= 255)
                {
                    bytes.WriteByte((byte)n);
                }
                else
                {
                    Add(pair.Head);
                }

                term = pair.Tail;
            }

            if (term is BitString bb && bb.IsBinary)
            {
                bb.WriteTo(bytes);
            }
            else if (term != Empty)
            {
                throw Failure(ErlangErrorReasons.BadArgument);
            }
        }

        Add(x);

        return bytes.ToArray();
    }

    public static object Encode(object t, object options)
    {
        var opts = new EtfEncodingOptions { MapEntries = BeamOtpEtfCompression.MapEntries };
        foreach (var o in Each(options))
        {
            opts = o is BitOptionDeterministic ? opts with
            {
                Deterministic = true
            }

            : o is BitOptionCompressed ? opts with
            {
                CompressionLevel = 6
            }

            : (o as object[]) switch
            {
                [BitOptionMinorVersion, var n] => opts with
                {
                    MinorVersion = Int(n)
                },
                [BitOptionCompressed, var n] => opts with
                {
                    CompressionLevel = Int(n)
                },
                _ => throw Failure(ErlangErrorReasons.BadArgument)
            };
        }

        return new BitString(ExternalTermFormat.Encode(ToTerm(t), opts));
    }

    public static object Compressed(object value) => new BitString(BeamOtpEtfCompression.CompressPayload(Io(value)));
}
