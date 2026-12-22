namespace Erlang;

internal static class StringComparisonSource
{
    internal const string Equal = "equal_1";
    internal const string EqualFold = "equal_nocase";
    internal const string EqualNormalized = "equal_norm";
    internal const string EqualNormalizedFold = "equal_norm_nocase";
    internal const string GraphemeLength = "str_to_gcl_and_length";
    internal const string GraphemeLoop = "gcl_and_length";
    internal const string IndexMap = "str_to_indexmap";
    internal const string MapLoop = "str_to_map";
    internal const int EqualThreeHead = 305;
    internal const int EqualFourHead = 342;
    internal const int EqualCall = 1174;
    internal const int EqualFoldCall = 1182;
    internal const int EqualNormalizedCall = 1191;
    internal const int EqualNormalizedFoldCall = 1200;
    internal const int SimilarityLeft = 1063;
    internal const int SimilarityRight = 1064;
    internal const int GraphemeStart = 2380;
    internal const int GraphemeNext = 2383;
    internal const int GraphemeError = 2387;
    internal const int IndexStart = 2391;
    internal const int IndexNext = 2396;
    internal const int IndexError = 2399;
}
