namespace Erlang;

internal sealed class CpuTopologyState
{
    private readonly object gate = new();
    private Term defined = Term.A(ProcessRegistryAtoms.Undefined);
    private readonly Lazy<ProcessorCapacity> capacity = new(ProcessorCapacity.Detect);
    private readonly Lazy<Term> detected = new(Detect);
    private string order = SchedulerCpuBindingNames.Unbound;
    private RuntimeActorDispatcher? dispatcher;

    internal Term ReadCapacity(string key) => capacity.Value.Read(key);

    internal void Attach(RuntimeActorDispatcher owner) => dispatcher = owner;

    private Term Used => defined is Cons ? defined : detected.Value;

    private static Term Detect()
    {
        if (OperatingSystem.IsWindows())
        {
            try
            {
                return WindowsSchedulerAffinity.Detect();
            }
            catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException
                or NotSupportedException or BadImageFormatException or ErlangException)
            {
                // No complete topology is available for this processor group.
            }
        }

        return Term.A(ProcessRegistryAtoms.Undefined);
    }

    internal Term Order
    {
        get
        {
            lock (gate) return Term.A(order);
        }
    }

    internal Term Bindings => dispatcher!.ReadSchedulerBindings();

    internal Term SetOrder(string requested)
    {
        lock (gate)
        {
            Term previous = Term.A(order);
            if (requested == order && order == SchedulerCpuBindingNames.Unbound) return previous;
            Install(requested, Used);
            order = requested;

            return previous;
        }
    }

    private void Install(string requested, Term topology)
    {
        if (requested == SchedulerCpuBindingNames.Unbound)
        {
            dispatcher!.SetSchedulerBindings([]);

            return;
        }
        if (!OperatingSystem.IsWindows() || topology is not Cons || dispatcher is null)
            throw new ErlangException(SchedulerCpuBindingNames.NotSupported);
        nuint allowed = WindowsProcessorInfo.AvailableProcessors();
        if (allowed == 0) throw new ErlangException(SchedulerCpuBindingNames.NotSupported);
        dispatcher.SetSchedulerBindings(SchedulerBindingOrder.Select(topology, requested, allowed));
    }

    public Term Set(Term value)
    {
        Term validated = CpuTopologyValidation.Read(value);
        lock (gate)
        {
            Term previous = Used;
            if (order != SchedulerCpuBindingNames.Unbound)
                Install(order, validated is Cons ? validated : detected.Value);
            defined = validated;

            return previous;
        }
    }

    public Term Get(string selector)
    {
        lock (gate)
        {
            return selector switch
            {
                CpuTopologyStateNames.Used => Used,
                CpuTopologyStateNames.Defined => defined,
                CpuTopologyStateNames.Detected => detected.Value,
                _ => throw new ErlangException(ErlangErrorReasons.BadArgument)
            };
        }
    }
}
