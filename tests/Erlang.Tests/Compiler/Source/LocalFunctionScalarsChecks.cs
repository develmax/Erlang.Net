namespace Erlang.Tests;

internal static class LocalFunctionScalarsChecks
{
    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(LocalFunctionScalarsNames.Failure);
    }

    private static Term Field(byte[] wire, ref int offset)
    {
        byte[] packet = [LocalFunctionScalarsNames.Version, .. wire.AsSpan(offset).ToArray()];
        EtfDecodedTerm result = ExternalTermFormat.DecodeOne(packet, new EtfDecodeOptions { LocalSeed = LocalFunctionScalarsNames.Seed });
        offset += result.Used - LocalFunctionScalarsNames.PlainEnvelope;

        return result.Term;
    }

    private static void Scalar(
        byte[] wire,
        ref int offset,
        Integer value,
        bool local
    )
    {
        int start = offset;
        Require((wire[offset] == LocalFunctionScalarsNames.Local) == local);
        Require(Field(wire, ref offset).Equals(value));
        if (!local) return;
        byte[] scalar = [LocalFunctionScalarsNames.Version, .. wire.AsSpan(start, offset - start).ToArray()];
        scalar[LocalFunctionScalarsNames.LocalEnvelope - 1] ^= 1;
        bool refused = false;
        try
        {
            ExternalTermFormat.DecodeOne(scalar, new EtfDecodeOptions { LocalSeed = LocalFunctionScalarsNames.Seed });
        }
        catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
        {
            refused = true;
        }
        Require(refused);
    }

    private static void SizeAndIoVec(Term function, EtfEncodingOptions options, byte[] encoded)
    {
        Require(ExternalTermFormat.EncodedSize(function, options) == encoded.Length);
        byte[] flat = ExternalTermFormat.EncodeIoVec(function, options).SelectMany(part => part.ToArray()).ToArray();
        Require(flat.SequenceEqual(encoded));
    }

    internal static async Task Local()
    {
        await using var runtime = new ProcessRuntime();
        FunctionTerm function = (FunctionTerm)runtime.ImportExternalTerm(DistDecodeBytes.StaticNormalFun).Term;
        foreach (int minor in new[] { 0, 1, 2 })
            foreach (bool local in new[] { false, true })
            {
                var options = new EtfEncodingOptions
                {
                    MinorVersion = minor,
                    Local = local,
                    LocalSeed = LocalFunctionScalarsNames.Seed,
                    LocalNode = LocalFunctionScalarsNames.Node,
                    FunctionOwner = runtime.InitializationPid
                };
                byte[] wire = ExternalTermFormat.Encode(function, options);
                SizeAndIoVec(function, options, wire);
                int start = local ? LocalFunctionScalarsNames.LocalEnvelope : LocalFunctionScalarsNames.PlainEnvelope;
                Require(wire[start] == LocalFunctionScalarsNames.NewFun);
                int offset = start + LocalFunctionScalarsNames.NewFunHeader;
                Require(Field(wire, ref offset).Equals(function.LocalIdentity!.Module));
                Scalar(
                    wire,
                    ref offset,
                    Term.I(function.LocalIdentity.OldIndex),
                    local
                );
                Scalar(
                    wire,
                    ref offset,
                    Term.I(function.LocalIdentity.OldUnique),
                    local
                );
            }
    }

    internal static async Task Export()
    {
        await using var runtime = new ProcessRuntime();
        FunctionTerm function = (FunctionTerm)runtime.ImportExternalTerm(LocalFunctionScalarsNames.ExportWire).Term;
        foreach (int minor in new[] { 0, 1, 2 })
            foreach (bool local in new[] { false, true })
            {
                var options = new EtfEncodingOptions
                {
                    MinorVersion = minor,
                    Local = local,
                    LocalSeed = LocalFunctionScalarsNames.Seed,
                    LocalNode = LocalFunctionScalarsNames.Node
                };
                byte[] wire = ExternalTermFormat.Encode(function, options);
                SizeAndIoVec(function, options, wire);
                int start = local ? LocalFunctionScalarsNames.LocalEnvelope : LocalFunctionScalarsNames.PlainEnvelope;
                Require(wire[start] == LocalFunctionScalarsNames.Export);
                int offset = start + LocalFunctionScalarsNames.ExportHeader;
                Require(Field(wire, ref offset).Equals(function.ExternalIdentity!.Module));
                Require(Field(wire, ref offset).Equals(function.ExternalIdentity!.Function));
                Scalar(
                    wire,
                    ref offset,
                    Term.I(function.Arity),
                    local
                );
                Require(offset == wire.Length);
            }
    }
}
