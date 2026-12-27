using static Erlang.SchedulerCpuBindingNames;

namespace Erlang;

internal static class SchedulerCpuBinding
{
    internal static Term Change(ProcessContext context, Term value)
    {
        context.Runtime.SendEmulatorWarning(context, CpuTopologyMessages.DeprecatedSchedulerBinding);
        string order = value switch
        {
            Atom { Name: Default } => ThreadNoNodeProcessorSpread,
            Atom
            {
                Name: Unbound or Spread or ProcessorSpread or ThreadSpread or
                ThreadNoNodeProcessorSpread or NoNodeProcessorSpread or NoNodeThreadSpread or NoSpread
            } atom => atom.Name,
            _ => throw new ErlangException(ErlangErrorReasons.BadArgument)
        };

        return context.Runtime.CpuTopology.SetOrder(order);
    }
}
