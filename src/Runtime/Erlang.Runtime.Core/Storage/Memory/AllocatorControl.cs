namespace Erlang;

internal static class AllocatorControl
{
    internal static Term Set(ProcessRuntime runtime, Term request)
    {
        if (request is not TupleTerm { Items.Count: 3 } tuple ||
            tuple.Items[0] is not Atom allocator ||
            tuple.Items[1] is not Atom parameter ||
            tuple.Items[2] is not Integer value ||
            !AllocatorGatherNames.Allocators.Contains(allocator.Name))
            throw new ErlangException(ErlangErrorReasons.BadArgument);

        // OTP checks the value as an unsigned word only for sbct on active alloc_util instances.
        // sys_alloc bypasses alloc_util and test_alloc is disabled in a release VM.
        if (allocator.Name is not (AllocatorBackendNames.System or AllocatorBackendNames.Test) &&
            parameter.Name == AllocatorBackendNames.SingleBlockThreshold &&
            (value.Value.Sign < 0 || value.Value > ulong.MaxValue))
            throw new ErlangException(ErlangErrorReasons.BadArgument);

        if (parameter.Name == AllocatorBackendNames.SingleBlockThreshold &&
            value.Value >= SingleBlockThreshold.MinimumBytes &&
            allocator.Name is not (AllocatorBackendNames.System or AllocatorBackendNames.Test) &&
            runtime.SetBlockThreshold(allocator.Name, (ulong)value.Value))
            return Term.A(CommonAtomNames.Ok);

        // Preserve the OTP release response for disabled owners and unsupported parameters.
        return Term.A(SystemAllocatorQueryNames.NotSupported);
    }
}
