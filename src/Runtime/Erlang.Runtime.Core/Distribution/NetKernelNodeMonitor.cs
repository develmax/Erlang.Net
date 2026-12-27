// Derived from lib/kernel/src/net_kernel.erl (OTP-29.2.1, Apache-2.0).
// Copyright Ericsson AB 1996-2026. See the original notices in Otp/Original.
namespace Erlang;

internal static class NetKernelNodeMonitor
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
            target.RegisterReviewedManagedLibrary789(
                NetKernelNativeNames.Module,
                RuntimeNodeMonitorNames.Flag,
                1,
                Change
            )));

    // monitor_nodes/1 (lines 477-481) delegates to the caller's process
    // flag. The empty-option error path is check_options([]) (2065-2071)
    // and mk_monitor_nodes_error/2 (2113-2121).
    private static async ValueTask<Term> Change(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        using var source = context.EnterSourceTailCall(NetKernelNativeNames.Module, RuntimeNodeMonitorNames.Flag);
        Term flag = arguments[0];
        try
        {
            Term count = await context.Runtime.Modules.Call(
                context,
                ErlangModuleNames.Module,
                ErlangModuleNames.ProcessFlag,
                [Term.A(RuntimeNodeMonitorNames.Flag), flag]
            );
            if (count is Integer)
                return Term.A(CommonAtomNames.Ok);
        }
        catch (ErlangException)
        {
            // OTP catches guest exceptions, including invalid flags.
        }

        return flag is Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False }
            ? Term.Tuple(Term.A(CommonAtomNames.Error), Term.A(NetKernelNativeNames.InternalError))
            : Term.A(CommonAtomNames.Error);
    }
}
