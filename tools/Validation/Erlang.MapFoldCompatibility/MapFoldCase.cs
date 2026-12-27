using Erlang;
using static MapFoldNames;

internal sealed record MapFoldCase(string Category, Term[] Arguments, Term Expected)
{
    private static MapFoldCase Parse(Term row)
    {
        if (row is not TupleTerm { Items: [Atom category, var args, TupleTerm result] }
            || !Counts.ContainsKey(category.Name)
            || result.Items is not ([Atom { Name: Value }, _] or [Atom { Name: Error }, _, _, _]))
            throw new InvalidDataException(Invalid);
        Term[] values = Cons.Items(args).ToArray();
        if (values.Length != FoldArity)
            throw new InvalidDataException(Invalid);

        return new MapFoldCase(category.Name, values, result);
    }

    private static void CheckDefaultDecoder(byte[] bytes)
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

    internal static MapFoldCase[] Read(ProcessRuntime runtime, byte[] bytes)
    {
        using var scope = runtime.EnterAtomScope();
        var seen = new HashSet<(string Module, string Name, int Arity)>();

        FunctionTerm External(ExternalFunctionIdentity identity, bool safe)
        {
            var key = (identity.Module.Name, identity.Function.Name, identity.Arity);
            if (safe || !Allowed.Contains(key))
                throw new InvalidDataException(Invalid);
            seen.Add(key);

            return runtime.Functions.External(runtime, identity);
        }

        CheckDefaultDecoder(bytes);
        var decoded = ExternalTermFormat.DecodeOne(bytes, new EtfDecodeOptions { ExternalFunctionFactory = External });
        CheckDefaultDecoder(bytes);
        if (decoded.Used != bytes.Length || !Allowed.SetEquals(seen))
            throw new InvalidDataException(Invalid);
        var tests = Cons.Items(decoded.Term).Select(Parse).ToArray();
        if (Counts.Any(pair => tests.Count(test => test.Category == pair.Key) != pair.Value))
            throw new InvalidDataException(Invalid);

        return tests;
    }
}
