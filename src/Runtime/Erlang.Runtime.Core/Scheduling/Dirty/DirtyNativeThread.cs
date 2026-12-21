namespace Erlang;

internal static class DirtyNativeThread
{
    [ThreadStatic] internal static ProcessContext? Owner;
    [ThreadStatic] internal static DirtyNativeKind Kind;

    internal static DirtyNativeKind Read(ProcessContext context) => ReferenceEquals(Owner, context) ? Kind : DirtyNativeKind.Normal;
}
