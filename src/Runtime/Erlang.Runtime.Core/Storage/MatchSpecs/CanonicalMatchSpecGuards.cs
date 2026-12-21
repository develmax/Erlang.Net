namespace Erlang;

internal static class CanonicalMatchSpecGuards
{
    internal static Term Invoke(ProcessContext context, string function, Term[] arguments)
        => context.Runtime.Modules.InvokeCanonicalMatchSpecGuard419(context, function, arguments);
}
