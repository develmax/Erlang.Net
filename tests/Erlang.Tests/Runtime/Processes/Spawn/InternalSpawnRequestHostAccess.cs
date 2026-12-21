using Erlang;
namespace Erlang.Tests;

internal static class InternalSpawnRequestHostAccess
{
    internal static ErlangFunction Body(ProcessRuntime runtime)
    {
        var type = typeof(ProcessRuntime).Assembly.GetType(InternalSpawnRequestHostNames.NativeType, true)!;
        object?[] args = [runtime, InternalSpawnRequestHostNames.Module, InternalSpawnRequestHostNames.Function, 4, null];
        Require((bool)type.GetMethod(InternalSpawnRequestHostNames.Capture, InternalSpawnRequestHostNames.Flags)!.Invoke(null, args)!);

        return (ErlangFunction)args[4]!;
    }

    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(InternalSpawnRequestHostNames.Failure);
    }

    internal static Term[] Arguments(Term options) => [Term.A(InternalSpawnRequestHostNames.TargetModule), Term.A(InternalSpawnRequestHostNames.Target), Nil.Value, options];

    internal static async Task<Term> ErrorReply(ProcessContext context, ReferenceTerm reference)
    {
        Term? value = await context.Mailbox.ReceiveAsync<Term>(
            term => term is TupleTerm { Items: [_, var id, _, _] } && id.Equals(reference) ? term : null,
            InternalSpawnRequestHostNames.Deadline,
            context.Cancellation
        );
        Require(value is TupleTerm);

        return value!;
    }
}
