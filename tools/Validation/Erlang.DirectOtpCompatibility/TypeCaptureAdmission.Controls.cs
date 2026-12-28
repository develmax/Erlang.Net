using System.Buffers.Binary;
using Erlang;
using static DirectCheckNames;
using static TypeCheckNames;

internal static partial class TypeCaptureAdmission
{
    private static void Reject(Func<Term> decode)
    {
        try
        {
            decode();
        }
        catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
        {
            return;
        }

        throw new InvalidDataException(Invalid);
    }

    internal static async Task Verify(ProcessContext context)
    {
        var options = new EtfEncodingOptions { FunctionOwner = context.Self };
        byte[] bytes = Convert.FromHexString(Fingerprint);
        int old = (int)(BinaryPrimitives.ReadUInt32BigEndian(bytes) >> LibraryCheckNames.UniqueShift);
        var identity = new LocalFunctionIdentity(
            Term.A(Module),
            null,
            From27,
            old,
            new BitString(bytes)
        );

        FunctionTerm Local(LocalFunctionIdentity code, int arity, params Term[] captures)
            => new(
                code,
                arity,
                captures,
                (_, _) => throw new InvalidOperationException(Invalid)
            );

        var newer = Local(identity, MapperArity);
        var older = Local(identity with { Index = From26 }, MapperArity, newer);
        foreach (var expected in new[] { newer, older })
        {
            byte[] sample = ExternalTermFormat.Encode(expected, options);
            var inert = (FunctionTerm)Read(sample);
            if (!inert.Equals(expected))
                throw new InvalidDataException(Invalid);
            Reject(() => TraversalCapture.Read(sample, library: false));
            Reject(() => TraversalCapture.Read(sample, library: true));
            Reject(() => CapturedFunctionAdmission.Characters.Read(sample));
            Reject(() => CapturedFunctionAdmission.Formatter.Read(sample));
            try
            {
                await inert.Invoke(context, [Nil.Value]);
            }
            catch (InvalidDataException)
            {
                continue;
            }

            throw new InvalidDataException(Invalid);
        }

        void Disallow(FunctionTerm value) => Reject(() => Decode(ExternalTermFormat.Encode(value, options)));
        Disallow(Local(identity with { Index = From27 - 1 }, MapperArity));
        Disallow(Local(identity with { LegacyIndex = From26 }, MapperArity));
        Disallow(Local(identity with { OldUnique = old + 1 }, MapperArity));
        Disallow(Local(identity with { Module = Term.A(ErlangModule) }, MapperArity));
        bytes[^1] ^= 1;
        Disallow(Local(identity with { Unique = new BitString(bytes) }, MapperArity));
        Disallow(Local(identity, MapperArity + 1));
        Disallow(Local(identity, MapperArity, newer));
        Disallow(Local(identity with { Index = From26 }, MapperArity));
        Disallow(Local(identity with { Index = From26 }, MapperArity, older));
        Disallow(Local(
            identity with { Index = From26 },
            MapperArity,
            newer,
            newer
        ));
        Disallow(Local(identity with { Index = From26 }, MapperArity, Nil.Value));
        var external = new ExternalFunctionIdentity(Term.A(Lists), Term.A(Reverse), MapperArity);
        Disallow(new FunctionTerm(external, (_, _) => throw new InvalidOperationException(Invalid)));
    }
}
