namespace Erlang;

internal static class ProcessHibernateRegistrations
{
    public static void Register(ModuleRegistry registry)
    {
        registry.Register(
            ErlangModuleNames.Module,
            ProcessHibernateNames.Function,
            0,
            (context, _) => InvokeInPlace(context)
        );
        registry.RegisterCanonicalRuntimeRead535(
            ErlangModuleNames.Module,
            ProcessHibernateNames.Function,
            3,
            (context, arguments) =>
        {
            if (arguments[0] is not Atom module || arguments[1] is not Atom function)
                throw new ErlangException(ErlangErrorReasons.BadArgument);
            var values = new List<Term>();
            Term remaining = arguments[2];
            while (remaining is Cons list && values.Count <= ProcessHibernateParameters.MaximumCourtesyArity)
            {
                values.Add(list.Head);
                remaining = list.Tail;
            }
            if (remaining is not Nil)
                throw new ErlangException(values.Count > ProcessHibernateParameters.MaximumCourtesyArity ? ErlangErrorReasons.SystemLimit : ErlangErrorReasons.BadArgument);

            throw new ProcessHibernateTransfer(
                module.Name,
                function.Name,
                values,
                // A guest can enter below a managed or host process root. Its
                // borrowed argument views still expire when that call unwinds.
                context.CurrentOwned506 is { CanBorrow507: true, BindingKind507: OwnedBindingKind.RuntimeRead535 }
            );
        }
        );
    }

    // Dynamic apply executes erlang.erl's exported one-instruction wrapper.
    // Static calls execute in the caller and retain their source location.
    private static async ValueTask<Term> InvokeInPlace(ProcessContext context)
    {
        using var wrapper = context.EnterSourceWrapperBody(ErlangModuleNames.Module, ProcessHibernateNames.Function, 0);
        using var continuation = context.EnterManagedFrame(0);

        return await Wait(context);
    }

    internal static ValueTask<Term> Wait(ProcessContext context) => context.Runtime.HibernateInPlace(context);
}
