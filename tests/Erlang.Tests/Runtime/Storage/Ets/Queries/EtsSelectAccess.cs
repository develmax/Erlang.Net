using System.Reflection;
using Erlang;

namespace Erlang.Tests;

internal static class EtsSelectAccess
{
    internal static IReadOnlyDictionary<(string Function, int Arity), ErlangFunction> Bodies(ProcessRuntime runtime)
        => (IReadOnlyDictionary<(string Function, int Arity), ErlangFunction>)typeof(ProcessRuntime).Assembly
            .GetType(EtsSelectNames.FacetType, true)!
            .GetMethod(EtsSelectNames.CreateBodies, BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [runtime])!;

    internal static ValueTask<Term> Call(
        IReadOnlyDictionary<(string Function, int Arity), ErlangFunction> bodies,
        ProcessContext context,
        string name,
        params Term[] arguments
    ) => bodies[(name, arguments.Length)](context, arguments);

    internal static async Task BadArgument(Func<ValueTask<Term>> operation)
    {
        bool caught = false;
        try
        {
            _ = await operation();
        }
        catch (ErlangException error)
        {
            caught = error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument));
            EtsFoundationAccess.Require(error.StackTraceTerm is Cons);
        }
        EtsFoundationAccess.Require(caught);
    }
}
