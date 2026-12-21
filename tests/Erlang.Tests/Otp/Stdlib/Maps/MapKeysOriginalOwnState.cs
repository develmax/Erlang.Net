namespace Erlang.Tests;

internal static class MapKeysOriginalOwnState
{
    internal static void Check(Term value)
    {
        Term[] rows = Cons.Items(value).ToArray();
        MapKeysOriginalAccess.Require(rows.Length == MapKeysOriginalNames.OwnCases.Length);
        for (int index = 0; index < rows.Length; index++)
        {
            MapKeysOriginalAccess.Require(rows[index] is TupleTerm { Items.Count: 2 });
            var row = (TupleTerm)rows[index];
            MapKeysOriginalAccess.Require(row.Items[0].Equals(Term.A(MapKeysOriginalNames.OwnCases[index]))
                && row.Items[1] is TupleTerm);
            var result = (TupleTerm)row.Items[1];
            MapKeysOriginalAccess.Require(result.Items.Count == (index == 0 ? 3 : 2)
                && result.Items[0].Equals(Term.A(MapKeysOriginalNames.True)));
            if (index == 0)
                MapKeysOriginalAccess.Require(result.Items[1].Equals(result.Items[2]));
        }
    }
}
