namespace Erlang;

// Preserve the OTP default key order and the omission of an unregistered name.
internal static class ProcessInfoDefaultRegistrations
{
    internal static void Register(ModuleRegistry registry) => registry.RegisterCanonicalRuntimeRead535(
        ErlangModuleNames.Module,
        ProcessInfoNames.Function,
        ProcessInfoDefaultNames.Arity,
        async (context, arguments) =>
        {
            var projection = await context.Runtime.QueryDefaultLogicalProcessInfo(context, arguments[0]);
            context.Cancellation.ThrowIfCancellationRequested();

            return projection.Exists ? Cons.From(projection.AvailableFields) : ProcessInfoAtoms.Undefined;
        }
    );
}
