internal static class KeyCheckNames
{
    internal const string Run = "--keys";
    internal const string Tails = "--tails";
    internal const int TailsTotal = 616;
    internal const int TailsErrors = 508;
    internal static readonly (string Function, int Arity)[] TailsApi = [("suffix", 2), ("foreach", 2)];
    internal const string Prefix = "--prefix";
    internal const int PrefixTotal = 441;
    internal const int PrefixErrors = 239;
    internal static readonly (string Function, int Arity)[] PrefixApi = [("prefix", 2)];
    internal const int Total = 2464;
    internal const int Errors = 1780;
    internal static readonly (string Function, int Arity)[] Api =
    [
        ("keydelete", 3),
        ("keyreplace", 4),
        ("keystore", 4),
        ("keytake", 3)
    ];
}
