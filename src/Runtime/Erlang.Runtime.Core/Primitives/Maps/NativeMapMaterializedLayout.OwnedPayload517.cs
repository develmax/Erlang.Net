namespace Erlang;

internal sealed partial class NativeMapMaterializedLayout
{
    // Trusted registered views only. Ordinary portable materialization keeps its
    // existing defensive-copy constructor and never enters this overload.
    internal NativeMapMaterializedLayout(
        ProcessRuntime runtime,
        object domain,
        OwnedMapPayload payload,
        HamtViewNode? root,
        NifNativeMapHashRetention? retention
    )
    {
        owner = new(runtime);
        Domain = domain;
        PhysicalEntries = payload.Physical;
        Root = root;
        HashRetention = retention;
    }
}
