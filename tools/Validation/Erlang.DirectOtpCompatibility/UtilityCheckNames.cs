internal static class UtilityCheckNames
{
    internal const string Run = "--utilities";
    internal const int Modules = 3;
    internal const int Entries = 31;
    internal const int Cases = 5058;
    internal const string Names = "asn1ct_name";
    internal const string Environment = "rec_env";
    internal const string Versions = "versions";
    internal const string Keys = "utility_keys";
    internal const string Bind = "utility_bind";
    internal const string Recursive = "bind_recursive";
    internal const string NewKey = "new_key";
    internal const string NewKeys = "new_keys";
    internal const string Minimum = "min";
    internal const string ConvertInteger = "integer_to_binary";
    internal const string RecursiveMap = "rec";
    internal const string Get = "get";
    internal const string Lookup = "lookup";
    internal const string KeyList = "keys";
    internal const string Size = "size";
    internal const string Delete = "delete";
    internal const string RandomModule = "rand";
    internal const string Math = "math";

    internal static bool Expected(string module, string[] dependencies) => module switch
    {
        Names => dependencies is [DirectCheckNames.ErlangModule, DirectCheckNames.Lists],
        Environment => dependencies is [DirectCheckNames.ErlangModule, DirectCheckNames.Lists, CompilerCheckNames.Maps, RandomModule],
        Versions => dependencies is [DirectCheckNames.ErlangModule, DirectCheckNames.Lists, MarkupCheckNames.Strings, MarkupCheckNames.Characters],
        _ => false
    };

    internal static bool Test(LinkedCase test) => test.Name == test.Probe.Module && test.Kind switch
    {
        LinkedCheckNames.Direct => true,
        Keys => test.Name == Environment && test.Probe.Function is NewKey or NewKeys,
        Bind => test.Name == Environment && test.Probe.Function == Recursive,
        _ => false
    };
}
