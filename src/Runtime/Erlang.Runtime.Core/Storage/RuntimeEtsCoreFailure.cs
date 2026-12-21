namespace Erlang;

// Typed internal failure, not yet the source native BIF frame/error_info wrapper.
internal sealed class RuntimeEtsCoreFailure(RuntimeEtsCoreCause cause) : Exception
{
    internal RuntimeEtsCoreCause Cause { get; } = cause;
}
