internal static class KeyCheckNames
{
    internal const string Run = "--keys";
    internal const string FlatMap = "--flatmap";
    internal const string FlatMapUsage = "The list check accepts --flatmap CAPTURE MODE [ROOT].";
    internal const int FlatMapTotal = 1632;
    internal const int FlatMapErrors = 1596;
    internal const string FlatMapDigest = "4F3BD31299B62A83B8210D23CEEDF7EB1A7EF4036ACE3D0A40661D6A1AD05A91";
    internal static readonly (string Function, int Arity)[] FlatMapApi = [("flatmap", 2)];
    internal const string MapFoldLeft = "--mapfoldl";
    internal const string Sublist = "--sublist";
    internal const string TraversalUsage = "The list checks accept --mapfoldl CAPTURE MODE [ROOT] and --sublist CAPTURE MODE [ROOT].";
    internal const int MapFoldLeftTotal = 1278;
    internal const int MapFoldLeftErrors = 1242;
    internal const string MapFoldLeftDigest = "04F22CE2E43F49C24309EA570CB86E42972AAE4D0F8B268236432EC3B60EDC65";
    internal static readonly (string Function, int Arity)[] MapFoldLeftApi = [("mapfoldl", 3)];
    internal const int SublistTotal = 4080;
    internal const int SublistErrors = 3627;
    internal const string SublistDigest = "EA218F164EA89BA6D84C5F375BD522BE9CCFBBB8532FEE3AADDC2C8009657EBF";
    internal static readonly (string Function, int Arity)[] SublistApi = [("sublist", 2), ("sublist", 3)];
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
