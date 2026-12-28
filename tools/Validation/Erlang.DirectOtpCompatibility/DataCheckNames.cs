using static MarkupCheckNames;

internal static class DataCheckNames
{
    internal const string Run = "--data";
    internal const string Unicode = "xmerl_ucs";
    internal const string ErrorLogger = "error_logger";
    internal const string Fingerprint = "ECAC9C9766CA5629927FDD3997B0B8A3";
    internal const int LastIndex = 10;
    internal const int ClosureArity = 1;
    internal const int Modules = 9;
    internal const int Entries = 105;
    internal const int Cases = 10369;

    internal static bool Expected(string module, string[] dependencies) => module switch
    {
        Html or Sgml or Xml => dependencies is [Library],
        Library => dependencies is ["erlang", "lists", Unicode],
        OtpSgml => dependencies is ["erlang", ErrorLogger, Library],
        AddressParser => dependencies is ["erlang", "lists", Strings],
        Indented or PathScanner => dependencies is ["erlang", "lists", Library],
        Unicode => dependencies is ["erlang", ErrorLogger, "lists"],
        _ => false
    };
}
