namespace Erlang.Tests;

internal static class BeamUnicodeFieldTestNames
{
    internal const string StableWord = "TryStableWord492";
    internal const string InitializeWriter = "InitializeWritable";
    internal const string AppendWriter = "FromValidatedAppend";
    internal const string NativeAppendWriter = "AppendWritableBinary";
    internal const string Invocation = "EnterOwnedInvocation506";
    internal const string WriterBacking = "ResourceBacking577";
    internal const string WriterNative = "NativeStorage524";
    internal const string NativeWriterType = "OrdinaryBinaryBacking";
    internal const string WriterState = "IsWritable";
    internal const string WriterBinding = "WritableBinding";
    internal const string WriterStorage = "OwnedStorage577";
    internal const string WriterSlab = "Slab";
    internal const string WriterCells = "Cells";
    internal const string WriterOffset = "AllocationOffset526";
    internal const string ReadNumeric = "ReadNumeric556";
    internal const string WriterReserve = "Reserve";
    internal const string WriterAdopt = "AdoptGuestInto507";
    internal const string WriterSetLocal = "SetLocalGraph507";
    internal const string WriterClear = "Clear";
    internal const string WriterCollect = "Collect";
    internal const int WriterCapacity = 512;
    internal const int WriterInitialBytes = 128;
    internal const int WriterBaseWord = 1;
    internal const nuint WriterFlagMask = 3;
    internal const nuint CurrentWriter = 3;
    internal const string BoundedWord = "TryReadAlignedWord492";
    internal const string PortableView = "PortableView";
    internal const string RoundTrip = "runtime/beam/unicode-fields392/scalar-boundaries-big-little";
    internal const string IndependentBytesAndOffset = "runtime/beam/unicode-fields392/independent-surrogate-bytes-offset3";
    internal const string InvalidAndFlags = "runtime/beam/unicode-fields392/invalid-no-consume-no-write-and-flags";
}
