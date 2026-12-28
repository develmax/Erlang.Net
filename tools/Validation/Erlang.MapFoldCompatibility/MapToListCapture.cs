using Erlang;
using static MapToListNames;

internal static class MapToListCapture
{
    private static MapFoldCase Parse(Term row)
    {
        if (row is not TupleTerm { Items: [Atom group, var args, TupleTerm result] }
            || !Counts.ContainsKey(group.Name)
            || result.Items is not ([Atom { Name: MapFoldNames.Value }, _] or [Atom { Name: MapFoldNames.Error }, _, _, _]))
            throw new InvalidDataException(Invalid);
        Term[] values = Cons.Items(args).ToArray();
        if (values.Length != Arity)
            throw new InvalidDataException(Invalid);

        return new MapFoldCase(group.Name, values, result);
    }

    internal static MapFoldCase[] Read(ProcessRuntime runtime, byte[] bytes, bool ambient)
    {
        using var scope = runtime.EnterAtomScope();
        if (!ambient)
        {
            foreach (string atom in Atoms)
                AtomNameRegistry.Observe(atom);
            var ordinals = Atoms.Select(AtomNameRegistry.IndexOf).ToArray();
            if (!ordinals.SequenceEqual(ordinals.Order()) || ordinals.Distinct().Count() != Atoms.Length)
                throw new InvalidDataException(Invalid);
        }
        var decoded = ExternalTermFormat.DecodeOne(bytes, new EtfDecodeOptions());
        if (decoded.Used != bytes.Length)
            throw new InvalidDataException(Invalid);
        var tests = Cons.Items(decoded.Term).Select(Parse).ToArray();
        if (Counts.Any(pair => tests.Count(test => test.Category == pair.Key) != pair.Value))
            throw new InvalidDataException(Invalid);

        return tests;
    }
}
