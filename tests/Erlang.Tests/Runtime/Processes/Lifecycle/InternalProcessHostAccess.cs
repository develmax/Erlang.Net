using Erlang;
namespace Erlang.Tests;

internal static class InternalProcessHostAccess
{
    internal static ErlangFunction Body(ProcessRuntime runtime, string function, int arity)
    {
        var type = typeof(ProcessRuntime).Assembly.GetType(InternalProcessHostNames.NativeType, true)!;
        object?[] arguments = [runtime, InternalProcessHostNames.Module, function, arity, null];
        Require((bool)type.GetMethod(InternalProcessHostNames.Capture, InternalProcessHostNames.Flags)!.Invoke(null, arguments)!);

        return (ErlangFunction)arguments[4]!;
    }

    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(InternalProcessHostNames.Failure);
    }

    internal static async Task<Term> Reply(ProcessContext context, ReferenceTerm reference)
    {
        Term? reply = await context.Mailbox.ReceiveAsync<Term>(
            term => term is TupleTerm { Items: [var id, _] } && id.Equals(reference) ? term : null,
            InternalProcessHostNames.Deadline,
            context.Cancellation
        );
        Require(reply is TupleTerm);

        return ((TupleTerm)reply!).Items[1];
    }

    internal static async Task<Term> Resolve(ProcessContext context, ValueTask<Term> started)
    {
        Term value = await started;

        return value is ReferenceTerm reference ? await Reply(context, reference) : value;
    }
}
