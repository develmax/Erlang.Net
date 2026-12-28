internal static class MapToListNames
{
    internal const string Run = "--to-list";
    internal const string Ambient = "--to-list-ambient";
    internal const string Usage = "--to-list to-list.etf Managed|Beam|Isolated";
    internal const string Invalid = "Unexpected maps:to_list/1 oracle data or atom order.";
    internal const string ToList = "to_list";
    internal const int Arity = 1;
    internal static readonly string[] Atoms = ["f", "g"];
    internal static readonly Dictionary<string, int> Counts = new(StringComparer.Ordinal)
    {
        ["map"] = 79,
        ["iterator"] = 79,
        ["ascending"] = 79,
        ["descending"] = 79,
        ["exact"] = 5,
        ["atom_order"] = 1,
        ["custom"] = 8,
        ["bad_source"] = 19,
        ["bad_continuation"] = 6
    };
}
