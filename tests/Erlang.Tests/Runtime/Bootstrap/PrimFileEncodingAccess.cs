using System.Reflection;
using Erlang;

namespace Erlang.Tests;

internal static class PrimFileEncodingAccess
{
    internal static ErlangFunction? Capture(ProcessRuntime runtime, string function, int arity = 1)
    {
        object?[] args = [runtime.Modules, PrimFileEncodingTestNames.ModuleName, function, arity, null];
        bool captured = (bool)typeof(ProcessRuntime).Assembly.GetType(PrimFileEncodingTestNames.NativeType, true)!
            .GetMethod(PrimFileEncodingTestNames.Capture, BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, args)!;

        return captured ? (ErlangFunction)args[4]! : null;
    }

    internal static async Task BadArgument(Func<ValueTask<Term>> call)
    {
        bool rejected = false;
        try
        {
            _ = await call();
        }
        catch (ErlangException error)
        {
            rejected = error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument));
        }
        EtsFoundationAccess.Require(rejected);
    }
}
