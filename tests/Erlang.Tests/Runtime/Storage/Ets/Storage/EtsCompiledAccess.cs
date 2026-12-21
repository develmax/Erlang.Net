namespace Erlang.Tests;

internal static class EtsCompiledAccess
{
    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(EtsCompiledTestNames.Failure);
    }

    internal static Task Initialize(ProcessRuntime runtime)
        => runtime.InitializeModulesAsync(registry => RuntimeBootstrapEtsCompiled419.Register(runtime, registry)).AsTask();

    internal static ValueTask<Term> Call(ProcessContext context, string function, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            EtsCompiledTestNames.Module,
            function,
            args
        );

    internal static Term IdentitySpec => Term.List(Term.Tuple(Term.A(EtsCompiledTestNames.Wildcard), Nil.Value, Term.List(Term.A(EtsCompiledTestNames.Whole))));

    internal static Term TupleSpec => Term.List(Term.Tuple(Term.Tuple(Term.A(EtsCompiledTestNames.TupleOnly)), Nil.Value, Term.List(Term.A(EtsCompiledTestNames.True))));

    internal static ErlangFunction Body(ProcessRuntime runtime, string function, int arity)
        => ((Dictionary<(string Module, string Function, int Arity), ErlangFunction>)typeof(ModuleRegistry)
            .GetField(EtsCompiledTestNames.Functions, EtsCompiledTestNames.Members)!.GetValue(runtime.Modules)!)
            [(EtsCompiledTestNames.Module, function, arity)];

    internal static TupleTerm First(ErlangException error)
    {
        Require(error.Reason.Equals(Term.A(EtsCompiledTestNames.Badarg)) && error.StackTraceTerm is Cons { Head: TupleTerm { Items.Count: 4 } });
        var first = (TupleTerm)((Cons)error.StackTraceTerm).Head;
        Require(first.Items[0].Equals(Term.A(EtsCompiledTestNames.Module)));

        return first;
    }
}
