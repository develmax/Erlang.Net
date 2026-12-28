namespace Erlang.Tests;

internal static class TupleHeapNames
{
    internal const string Calls = "runtime/heap/tuple-placement-snapshot-and-shared-children";
    internal const string FailurePaths = "runtime/heap/tuple-badarg-and-next-sweep";
    internal const string TailCalls = "runtime/heap/tuple-last-and-only-continuations";
    internal const string Module = "tuple_heap";
    internal const string Source = ".tuple_heap.erl";
    internal const string Image = ".tuple_heap.beam";
    internal const string Samples = ".tuple_heap.etf";
    internal const string SourceDigest = "A24D44F744D6D9A0A17FF639B37ADF3FC7E9768936EEF2BCEC6F1EE10AE80CFA";
    internal const string ImageDigest = "48D1A8B1EE2F0F66779A0C6CDDE43224FCD65D89701D7042CC9564A89C188183";
    internal const string SampleDigest = "7C9A7884E8A6922AEB418A3E1ACF351791C9D3317D7837CD8241FD8716E31A65";
    internal const string Different = "Tuple heap fixture or process observation differs.";
    internal const string Minimum = "min_heap_size";
    internal const string ResumeWorker = "check";
    internal const string Done = "done";
    internal const string Down = "DOWN";
    internal const int FirstHeap = 233;
    internal const int PlacementRows = 252;
    internal const int RecoveryRows = 336;
    internal const int TailRows = 120;
    internal const int TotalRows = PlacementRows + RecoveryRows + TailRows;

    internal const string Aliases = "runtime/heap/tuple-repeated-boxes-through-static-dynamic-and-apply";
    internal const string Frames = "runtime/heap/tuple-apply-tail-removes-the-callers-frame";
    internal const string AliasModule = "tuple_alias";
    internal const string AliasSource = ".tuple_alias.erl";
    internal const string AliasImage = ".tuple_alias.beam";
    internal const string AliasSourceDigest = "6B43458D9222E7CD7405C9BEE0377A98E78BB568E166745EE1D27D212190C82F";
    internal const string AliasImageDigest = "49912A81811FBBFB7B28F47A2AF2642FE4ACCDD04E48F9DF938CC69F980F959A";
    internal const string FacetDigest = "94185B35536AC2E14DE33DD04B19DEBDC83D6BE8CD27693FB9BB92FF5D3D63B0";
    internal const string AliasEntry = "run";
    internal const string AliasOk = "ok";
    internal const string Direct = "direct";
    internal const string Dynamic = "dynamic";
    internal const string ApplyList = "list";
    internal const string StackModule = "apply_tail_stack";
    internal const string Park = "park";
    internal const string StackSource = ".apply_tail_stack.erl";
    internal const string StackImage = ".apply_tail_stack.beam";
    internal const string StackSamples = ".apply_tail_stack.etf";
    internal const string StackSourceDigest = "1227F222026C20AFCA120030BB0FB02550753C80185D0AAA10555626629BB5DE";
    internal const string StackImageDigest = "6A5AE54A4A20ACD0C679368138204DC38A04EAB210AB72BBDAA1656A91E52DFF";
    internal const string StackSampleDigest = "85F8DFF8A7C011A3EED1C8EAF15C4A8657CA93D9CD500CE5F824FC9AC51E5C5D";
    internal const int StackRows = 4;

    internal const string MatureCases = "runtime/heap/tuple-test-heap-mature-survivors-and-peak";
    internal const string MatureModule = "tuple_promotion";
    internal const string MatureSource = ".tuple_promotion.erl";
    internal const string MatureImage = ".tuple_promotion.beam";
    internal const string MatureSamples = ".tuple_promotion.etf";
    internal const string MatureSourceDigest = "8B507263311903C3F8CD0FDBCD28B937C4941A76D118A0F44B09D636A78C0472";
    internal const string MatureImageDigest = "37CEDD4003FD03928A753B679F9CCBCE7FA4323B8824545FE75D2B84508D39A9";
    internal const string MatureSampleDigest = "571F27E9BCD5EE34379BB58FE28C04F182A75BC2FF89D49A53A00D6B45AF9446";
    internal const int MatureRows = 420;

    internal const string Admission = "runtime/heap/tuple-reject-before-promoting-or-extending";
    internal const string PromotionFailure = "Heap admission, physical ownership or generation changed unexpectedly.";
    internal const string Maximum = "runtime/heap/tuple-maximum-heap-stack-and-deferred-growth";
    internal const string LimitSamples = ".tuple_limits.etf";
    internal const string LimitDigest = "05524C4AC3A4F774BF7ADEC9C9FD0C0C5D2441A7BF7FBBEB80C2ABDC62B49FEF";
    internal const int LimitRows = 660;
    internal const string AfterReady = "after_ready";
}
