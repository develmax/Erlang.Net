namespace Erlang;

internal sealed partial class RuntimeDriverFrontend
{
    internal NativeDistributionBinding BindDistribution457(PortTerm port, RuntimeDistributionPendingEntry entry)
    {
        RequireReady();

        return ports.BindDistribution457(port, entry, transport);
    }
}
