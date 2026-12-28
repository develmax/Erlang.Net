using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using B = DirectOtpSegmentNames;
using S = DirectOtpServiceNames;
using T = DirectOtpTraversalNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    private DirectOtpValue WriteBinary(int line, object segments)
    {
        var fields = P.Each(segments).ToArray();
        if (fields.Length == 0)
            return new("new BitString([])");
        if (graph.Module == DirectOtpUtilityNames.Versions
            && fields is [object[] element] && element is [B.Element, _, object[] text, B.Default, var options]
            && text is [T.String, _, var characters] && options is P.Link && P.Each(options).ToArray() is [DirectOtpAssemblerNames.Utf8])
        {
            var values = P.Each(characters).ToArray();
            if (values.Length is < 1 or > 3 || values.Any(item => item is not (long and >= 0 and <= 127)))
                throw Unsupported(text);

            return new("new BitString([" + string.Join(", ", values.Select(value => Number((long)value))) + "])");
        }
        bool assembler = AssemblerWords(fields);
        if (!assembler && fields.Length > 2)
            throw Unsupported(segments);
        var parts = new List<DirectOtpValue>();
        foreach (object field in fields)
        {
            if (field is not object[] row || row is not [B.Element, _, object[] input, var size, var flags])
                throw Unsupported(field);
            if (assembler)
            {
                parts.Add(new("DirectOtpCompilerBinary.Part.Integer", Value(input), new DirectOtpValue(Number(B.DoubleWord))));
                continue;
            }
            if (input is not [N.Variable, _, _] && !(input is [T.Operator, _, S.Subtract, object[] x, object[] n]
                && x is [N.Variable, _, _] && n is [N.Integer, _, 1L]))
                throw Unsupported(input);
            if (flags is B.Default && size is object[] width && width is [N.Integer, _, long bits]
                && bits is B.Byte or B.Word or B.QuadWord)
                parts.Add(new("DirectOtpCompilerBinary.Part.Integer", Value(input), new DirectOtpValue(Number(bits))));
            else if (size is B.Default && flags is P.Link tags && P.Each(tags).ToArray() is [B.ByteTail or B.BitTail])
                parts.Add(new(P.Each(tags).First() is B.ByteTail ? "DirectOtpCompilerBinary.Part.Bytes" : "DirectOtpCompilerBinary.Part.Bits", Value(input)));
            else
                throw Unsupported(row);
        }

        return new(
            "DirectOtpCompilerBinary.Build",
            new DirectOtpValue("context"),
            FrameValue(line),
            new DirectOtpValue("[", [.. parts])
        );
    }
}
