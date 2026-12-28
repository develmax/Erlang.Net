using System.Buffers.Binary;
using Erlang;
using static DirectCheckNames;
using static SsaCheckNames;

// Definitions and uses retain a local callback in the failed fold frame.
// Accept the two closed functions only in that exact source position.
internal static partial class SsaCaptureAdmission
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
            || (code.Index, arity) is not ((DefinitionsIndex, InstructionArity) or (UsesIndex, BlockArity))
            || environment.Count != 0)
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
        var missing = new HashSet<(int Index, bool Consumed)>
        {
            (DefinitionsIndex, false), (DefinitionsIndex, true), (UsesIndex, false), (UsesIndex, true)
        };
        int next = 0;
        foreach (var module in Cons.Items(capture).Cast<TupleTerm>())
            foreach (var row in Cons.Items(module.Items[2]).Cast<TupleTerm>())
            {
                if (row.Items is not [Atom { Name: LinkedCheckNames.Direct }, Atom { Name: Module }, Atom target, Cons args, TupleTerm outcome]
                    || outcome.Items is not [Atom { Name: ExceptionTag }, Atom { Name: ErlangExceptionClasses.Error },
                        Atom { Name: ErlangErrorReasons.FunctionClause }, Cons { Head: TupleTerm frame }]
                    || frame.Items is not [Atom { Name: Module }, Atom operation, Cons supplied, _]
                    || Cons.Items(supplied).ToArray() is not [Atom { Name: BadLabels }, FunctionTerm callback, MapTerm blocks, MapTerm acc])
                    continue;

                if (next >= functions.Count || !ReferenceEquals(callback, functions[next++])
                    || Cons.Items(args).ToArray() is not [var labels, MapTerm source] || !source.Equals(blocks))
                    throw new InvalidDataException(Invalid);
                int expected = (target.Name, operation.Name) switch
                {
                    (Definitions, InstructionHelper) => DefinitionsIndex,
                    (Uses, BlockHelper) => UsesIndex,
                    _ => throw new InvalidDataException(Invalid)
                };
                bool consumed = labels switch
                {
                    Atom { Name: BadLabels } => false,
                    Cons { Head: Integer index, Tail: Atom { Name: BadLabels } } when index.Value.IsZero => true,
                    _ => throw new InvalidDataException(Invalid)
                };
                if (callback.LocalIdentity?.Index != expected || acc.Entries.Count != (consumed ? BlockEntries : 0)
                    || !missing.Remove((expected, consumed)))
                    throw new InvalidDataException(Invalid);
            }
        if (next != functions.Count || missing.Count != 0)
            throw new InvalidDataException(Invalid);
    }
}
