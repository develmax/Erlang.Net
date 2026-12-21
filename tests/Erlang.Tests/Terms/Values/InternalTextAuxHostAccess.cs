using System.Text;
using Erlang;
namespace Erlang.Tests;

internal static class InternalTextAuxHostAccess
{
    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(InternalTextAuxHostNames.Failure);
    }

    internal static ErlangFunction Body(ProcessRuntime runtime, string function, int arity)
    {
        var type = typeof(ProcessRuntime).Assembly.GetType(InternalTextAuxHostNames.NativeType, true)!;
        object?[] arguments = [runtime, InternalTextAuxHostNames.Module, function, arity, null];
        Require((bool)type.GetMethod(InternalTextAuxHostNames.Capture, InternalTextAuxHostNames.Flags)!.Invoke(null, arguments)!);

        return (ErlangFunction)arguments[4]!;
    }

    internal static Term Bytes(string value) => Cons.From(Encoding.UTF8.GetBytes(value).Select(item => Term.I(item)));

    internal static byte[] Display(ProcessRuntime runtime, Term value)
    {
        var type = typeof(ProcessRuntime).Assembly.GetType(InternalTextAuxHostNames.WriterType, true)!;
        object writer = Activator.CreateInstance(type, [runtime])!;

        return (byte[])type.GetMethod(InternalTextAuxHostNames.Write, InternalTextAuxHostNames.Flags)!.Invoke(writer, [value])!;
    }

    internal static async Task<IReadOnlyList<int>> RunAuxiliary(ProcessRuntime runtime)
    {
        object dispatcher = typeof(ProcessRuntime).GetField(InternalTextAuxHostNames.Dispatcher, InternalTextAuxHostNames.Flags)!.GetValue(runtime)!;
        var observed = new List<int>();
        Action<int> body = identity =>
{
    lock (observed) observed.Add(identity);
};
        object batch = dispatcher.GetType().GetMethod(InternalTextAuxHostNames.Prepare, InternalTextAuxHostNames.Flags)!.Invoke(dispatcher, [body])!;
        batch.GetType().GetMethod(InternalTextAuxHostNames.Publish, InternalTextAuxHostNames.Flags)!.Invoke(batch, null);
        Task completion = (Task)batch.GetType().GetProperty(InternalTextAuxHostNames.Completion, InternalTextAuxHostNames.Flags)!.GetValue(batch)!;
        await completion.WaitAsync(InternalTextAuxHostNames.Deadline);
        lock (observed) return observed.Order().ToArray();
    }
}
