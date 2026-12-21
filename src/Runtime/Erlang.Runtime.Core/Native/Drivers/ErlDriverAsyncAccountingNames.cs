namespace Erlang;

internal static class ErlDriverAsyncAccountingNames
{
    internal const int NativeRowBytes = 88;

    internal const string Create = "erldrv420_async_create_msacc1126";
    internal const string Info = "erldrv420_async_msacc_info1126";
    internal const string Control = "erldrv420_async_msacc_control1126";
    internal const string Finish = "erldrv420_async_msacc_finish1126";
    internal const string QpcInfo = "erldrv420_async_msacc_qpc1139";
    internal const ulong PublicFrequency = 1000000000;
    internal const string ReentrantClose = "Native async completion callback cannot synchronously close its own physical worker";
    internal const string Invalid = "Invalid actual native async accounting record";
    internal const uint Version = 1126;
    internal const int States = 7;
}
