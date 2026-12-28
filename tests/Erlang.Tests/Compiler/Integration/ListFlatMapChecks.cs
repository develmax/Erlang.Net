using static Erlang.Term;
using static Erlang.Tests.ListFlatMapNames;

namespace Erlang.Tests;

internal static class ListFlatMapChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Empty, () => Run(VerifyEmpty));
        test(Branches, () => Run(VerifyBranches));
        test(Callback, () => Run(VerifyCallback));
        test(Improper, () => Run(VerifyImproper));
        test(Append, () => Run(VerifyAppend));
        test(Deep, () => Run(VerifyMany));
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static async Task Run(Func<ProcessContext, Task> test)
    {
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(Module)]),
            new RuntimeLibraryStartupOptions { ManagedOnly = true },
            CancellationToken.None
        );
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            await test(context);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static ValueTask<Term> Call(ProcessContext context, Term callback, Term source) =>
        context.Runtime.Modules.Call(
            context,
            Module,
            Function,
            [callback, source]
        );

    private static async Task<TupleTerm> FailureOn(
        ProcessContext context,
        Term callback,
        Term source,
        string reason
    )
    {
        try
        {
            await Call(context, callback, source);
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == ErlangExceptionClasses.Error && error.Reason.Equals(A(reason)));
            if (error.StackTraceTerm is Cons { Head: TupleTerm first })
                return first;
        }

        throw new InvalidOperationException(Failure);
    }

    private static async Task VerifyEmpty(ProcessContext context)
    {
        var callback = new FunctionTerm(1, (_, _) => throw new InvalidOperationException(Failure));
        Require(await Call(context, callback, Nil.Value) is Nil);
        var wrong = new FunctionTerm(2, (_, _) => throw new InvalidOperationException(Failure));
        foreach (Term input in new Term[] { Nil.Value, A(Marker), Term.List(I(1)) })
        {
            var frame = await FailureOn(
                context,
                wrong,
                input,
                ErlangErrorReasons.FunctionClause
            );
            Require(frame.Items is [Atom { Name: Module }, Atom { Name: Function }, var args, _]
                && args.Equals(Term.List(wrong, input)));
        }
    }

    private static async Task VerifyBranches(ProcessContext context)
    {
        int calls = 0;
        var echo = new FunctionTerm(1, (_, args) =>
        {
            calls++;

            return ValueTask.FromResult(args[0]);
        });
        var left = Term.List(I(1));
        var right = Term.List(I(2), I(3));
        var output = await Call(context, echo, Term.List(left, Nil.Value, right));
        Require(calls == 3 && output.Equals(Term.List(I(1), I(2), I(3))));
    }

    private static async Task VerifyCallback(ProcessContext context)
    {
        int calls = 0;
        var callback = new FunctionTerm(1, (_, args) =>
        {
            calls++;
            if (calls == 2)
                throw new ErlangException(Marker);

            return ValueTask.FromResult(args[0]);
        });
        var first = await FailureOn(
            context,
            callback,
            Term.List(A(Invalid), I(1), Nil.Value),
            Marker
        );
        Require(calls == 2 && first.Items is [Atom { Name: Module }, Atom { Name: Helper }, _, _]);
    }

    private static async Task VerifyImproper(ProcessContext context)
    {
        var echo = new FunctionTerm(1, (_, args) => ValueTask.FromResult(args[0]));
        var frame = await FailureOn(
            context,
            echo,
            new Cons(A(Invalid), A(Marker)),
            ErlangErrorReasons.FunctionClause
        );
        Require(frame.Items is [Atom { Name: Module }, Atom { Name: Helper }, var args, _]
            && args.Equals(Term.List(echo, A(Marker))));
    }

    private static async Task VerifyAppend(ProcessContext context)
    {
        var echo = new FunctionTerm(1, (_, args) => ValueTask.FromResult(args[0]));
        Term bad = new Cons(I(1), A(Marker));
        Term remainder = Term.List(I(2), I(3));
        var frame = await FailureOn(
            context,
            echo,
            Term.List(A(Invalid), bad, remainder),
            ErlangErrorReasons.BadArgument
        );
        Require(frame.Items is [Atom { Name: ListFlatMapNames.Erlang }, Atom { Name: ErlangOperators.Append }, var args, _]
            && args.Equals(Term.List(bad, remainder)));
    }

    private static async Task VerifyMany(ProcessContext context)
    {
        int calls = 0;
        var callback = new FunctionTerm(1, (_, args) =>
        {
            Require(args[0].Equals(I(calls++)));

            return ValueTask.FromResult<Term>(Term.List(args[0], Tuple(args[0])));
        });
        var input = Cons.From(Enumerable.Range(0, Iterations).Select(value => I(value)));
        var output = await Call(context, callback, input);
        Require(calls == Iterations);
        for (int index = 0; index < Iterations; index++)
        {
            if (output is not Cons { Head: var value, Tail: Cons second }
                || !value.Equals(I(index)) || !second.Head.Equals(Tuple(value)))
                throw new InvalidOperationException(Failure);
            output = second.Tail;
        }
        Require(output is Nil);
    }
}
