using System.Buffers.Binary;
using Erlang;
using static DirectCheckNames;
using static SharingCheckNames;

// Malformed fold inputs retain the callback in the first stack frame.
// Only those four sites and their source captures are valid in this file.
internal static partial class SharingCaptureAdmission
{
    internal static Term Read(byte[] bytes)
    {
        RejectDefault(bytes);
        var functions = new List<FunctionTerm>();
        var decoded = ExternalTermFormat.DecodeOne(
            bytes,
            new EtfDecodeOptions
            {
                LocalFunctionFactory = (code, arity, environment) =>
                {
                    var value = Inert(code, arity, environment);
                    functions.Add(value);

                    return value;
                }
            }
        );
        if (decoded.Used != bytes.Length)
            throw new InvalidDataException(Invalid);
        CheckFrames(decoded.Term, functions);
        VerifyRejections(decoded.Term, functions);
        RejectDefault(bytes);

        return decoded.Term;
    }

    private static void RejectDefault(byte[] bytes)
    {
        try
        {
            ExternalTermFormat.Decode(bytes);
        }
        catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
        {
            return;
        }

        throw new InvalidDataException(Invalid);
    }

    private static FunctionTerm Inert(
        EtfLocalFunctionCode code,
        int arity,
        IReadOnlyList<Term> environment
    )
    {
        byte[] unique = code.Unique.ToArray();
        if (code.Module.Name != Module || code.Index != code.OldIndex || Convert.ToHexString(unique) != Fingerprint
            || code.OldUnique != BinaryPrimitives.ReadUInt32BigEndian(unique) >> LibraryCheckNames.UniqueShift
            || (code.Index, arity) is not ((Embed or Phi, ListArity) or (SetCall or InitElements, MapArity))
            || environment.Count != 1)
            throw new InvalidDataException(Invalid);
        var identity = new LocalFunctionIdentity(
            code.Module,
            null,
            code.Index,
            code.OldUnique,
            code.Unique,
            code.OldIndex
        );

        return new FunctionTerm(
            identity,
            arity,
            environment,
            (_, _) => throw new InvalidDataException(Invalid)
        );
    }

    private static void CheckFrames(Term capture, List<FunctionTerm> functions)
    {
        var expected = new Dictionary<int, int>
        {
            [Embed] = ListErrors,
            [Phi] = ListErrors,
            [SetCall] = MapErrors,
            [InitElements] = MapErrors
        };
        int consumed = 0;
        foreach (var module in Cons.Items(capture).Cast<TupleTerm>())
            foreach (var row in Cons.Items(module.Items[2]).Cast<TupleTerm>())
            {
                if (row.Items is not [_, Atom { Name: Module }, Atom target, Cons arguments, TupleTerm outcome]
                    || outcome.Items is not [_, _, _, Cons { Head: TupleTerm frame }]
                    || frame.Items is not [Atom owner, Atom operation, Cons { Head: FunctionTerm fn }, _])
                    continue;
                if (consumed == functions.Count || !ReferenceEquals(fn, functions[consumed++]))
                    throw new InvalidDataException(Invalid);
                var values = Cons.Items(arguments).ToArray();
                (int site, Term source) = (owner.Name, operation.Name, target.Name) switch
                {
                    (Maps, MapFold, New) when values is [Cons first, _, _] => (InitElements, first.Head),
                    (Maps, MapFold, SetResult) when values.Length == 4 => (SetCall, values[0]),
                    (Lists, ListFold, EmbedIn) when values.Length == 3 => (Embed, values[0]),
                    (Lists, ListFold, MakePhi) when values.Length == 4 => (Phi, values[2]),
                    _ => throw new InvalidDataException(Invalid)
                };
                if (fn.LocalIdentity?.Index != site || !fn.Environment[0].Equals(source)
                    || source is not TupleTerm record || !ValidRecord(record, site))
                    throw new InvalidDataException(Invalid);
                expected[site]--;
            }
        if (consumed != functions.Count || expected.Values.Any(value => value != 0))
            throw new InvalidDataException(Invalid);
    }

    private static bool ValidRecord(TupleTerm record, int site)
        => site == Phi
            ? record.Items is [Atom { Name: CompilerCheckNames.Graph }, MapTerm, MapTerm, MapTerm, Atom, Integer]
            : record.Items is [Atom { Name: Variable }, Integer];
}
