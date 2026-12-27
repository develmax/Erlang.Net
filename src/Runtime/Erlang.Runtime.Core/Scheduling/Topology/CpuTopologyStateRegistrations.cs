namespace Erlang;

internal static class CpuTopologyStateRegistrations
{
    public static void Register(ModuleRegistry registry)
    {
        registry.Register(
            ErlangModuleNames.Module,
            CpuTopologyStateNames.Set,
            1,
            (context, arguments) => ValueTask.FromResult(SetExternal(context, arguments[0]))
        );
    }

    private static Term SetExternal(ProcessContext context, Term value)
    {
        try
        {
            Term converted = CpuTopologyConversion.ToInternal(value);
            Term previous = context.Runtime.CpuTopology.Set(converted);

            return CpuTopologyFormatting.Format(previous);
        }
        catch (ErlangException error) when (error.Reason is not Atom { Name: CpuTopologyNames.InternalError })
        {
            // erlang:set_cpu_topology/1 catches validation errors in both the
            // external converter and the internal flag, then calls badarg_with_info.
            throw new ErlangException(ErlangErrorReasons.BadArgument)
            {
                ExplicitStackTrace = true,
                StackTraceTerm = context.CaptureErrorStack(
                    Term.List(value),
                    context.Runtime.ErrorHelperInfo357(context),
                    CpuTopologyStateNames.Set,
                    ErlangErrorHelperMetadata.BadArgumentWithInfo
                )
            };
        }
    }

    public static bool TrySystemFlag(
        ProcessContext context,
        Term flag,
        Term value,
        out Term result
    )
    {
        if (flag is Atom { Name: RuntimeSystemFlagNames.SchedulerBindType })
        {
            result = SchedulerCpuBinding.Change(context, value);

            return true;
        }
        if (flag is Atom { Name: CpuTopologyStateNames.External })
        {
            context.Runtime.SendEmulatorWarning(context, CpuTopologyMessages.Deprecated);
            result = SetExternal(context, value);

            return true;
        }
        if (flag is Atom { Name: CpuTopologyStateNames.Internal })
        {
            result = context.Runtime.CpuTopology.Set(value);

            return true;
        }
        result = null!;

        return false;
    }

    public static bool TrySystemInfo(ProcessContext context, Term query, out Term result)
    {
        if (query is Atom atom && ProcessorCapacityNames.IsSelector(atom.Name))
        {
            result = context.Runtime.CpuTopology.ReadCapacity(atom.Name);

            return true;
        }
        if (query is Atom { Name: RuntimeSystemFlagNames.SchedulerBindType })
        {
            result = context.Runtime.CpuTopology.Order;

            return true;
        }
        if (query is Atom { Name: SchedulerCpuBindingNames.Bindings })
        {
            result = context.Runtime.CpuTopology.Bindings;

            return true;
        }
        string selector = CpuTopologyStateNames.Used;
        bool external;
        if (query is Atom { Name: CpuTopologyStateNames.External })
            external = true;
        else if (query is TupleTerm { Items.Count: 2 } tuple && tuple.Items[0] is Atom { Name: CpuTopologyStateNames.Internal or CpuTopologyStateNames.External } type)
        {
            external = type.Name == CpuTopologyStateNames.External;
            if (tuple.Items[1] is not Atom which)
            {
                if (external)
                    throw new ErlangException(ErlangErrorReasons.BadArgument);

                throw InvalidInternalSelector();
            }
            selector = which.Name;
        }
        else
        {
            result = null!;

            return false;
        }
        if (!external && selector is not (CpuTopologyStateNames.Used or CpuTopologyStateNames.Defined or CpuTopologyStateNames.Detected))
            throw InvalidInternalSelector();
        Term topology = context.Runtime.CpuTopology.Get(selector);
        result = external ? CpuTopologyFormatting.Format(topology) : topology;

        return true;
    }

    private static ErlangException InvalidInternalSelector() => new(Nil.Value)
    {
        ExplicitStackTrace = true
    };
}
