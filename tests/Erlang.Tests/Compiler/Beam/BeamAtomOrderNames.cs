namespace Erlang.Tests;

internal static class BeamAtomOrderNames
{
    internal const string Direct = "runtime/beam/atom-order/direct-preparation-and-retry";
    internal const string ErlangBif = "runtime/beam/atom-order/erlang-prepare-loading-and-retry";
    internal const string InternalBif = "runtime/beam/atom-order/erts-internal-prepare-loading-and-retry";
    internal const string Policy = "runtime/beam/atom-order/metadata-and-denied-preparation";
    internal const string Failure = "Unexpected VM atom admission during BEAM preparation";
    internal const string Module = "admission_sample";
    internal const string Source = ".admission_sample.erl";
    internal const string SourceDigest = "3C1414E97C4C69DD39B8196713FCE500BE2D4946E99D43AB95E1B064D51C3C06";
    internal const string Image = ".admission_sample.beam";
    internal const string ImageDigest = "039F4A6B94D13EE408A6AE62980C1240F1022354F139BADD9E04344402F7D207";
    internal const string Wrong = "other_name";
    internal const string Line = "Line";
    internal const string Locals = "LocT";
    internal const int InvalidAtomIndex = 99;
    internal const string Erlang = "erlang";
    internal const string Internal = "erts_internal";
    internal const string Prepare = "prepare_loading";
    internal const string Error = "error";
    internal const string BadFile = "badfile";
    internal const int EarlyAtomCount = 2;
    internal const int TableAtomCount = 3;
    internal const int FirstLiteralCount = 5;
    internal static readonly string[] Markers =
    [
        "admit_key_a", "admit_key_b", "admit_key_c",
        "admit_value_1", "admit_value_2", "admit_value_3", "admit_value_4"
    ];
}
