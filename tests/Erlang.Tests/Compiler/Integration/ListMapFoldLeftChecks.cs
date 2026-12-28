using static Erlang.Term;
using static Erlang.Tests.ListMapFoldLeftNames;

namespace Erlang.Tests;

internal static partial class ListMapFoldLeftChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Empty, () => Run(VerifyEmpty));
        test(Order, () => Run(VerifyOrder));
        test(Callback, () => Run(VerifyCallback));
        test(Improper, () => Run(VerifyImproper));
        test(Pair, () => Run(VerifyPair));
        test(Boundaries, () => Run(VerifyBoundaries));
        test(RangeCase, () => Run(VerifyRange));
        test(ReachedTail, () => Run(VerifyReachedTail));
        test(LongPrefix, () => Run(VerifyLongPrefix));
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

    private static ValueTask<Term> Call(
        ProcessContext context,
        Term callback,
        Term initial,
        Term list
    ) => context.Runtime.Modules.Call(
        context,
        Module,
        Function,
        [callback, initial, list]
    );

    private static Term Frame(string function, Term arity, int line) => Tuple(
        A(Module),
        A(function),
        arity,
        List(Tuple(A(ErlangSourceLocationNames.File), String(Module + Extension)), Tuple(A(ErlangSourceLocationNames.Line), I(line)))
    );

    private static async Task<Term> FailureOn(ValueTask<Term> invocation, Term reason)
    {
        try
        {
            await invocation;
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == ErlangExceptionClasses.Error && error.Reason.Equals(reason));
            Require(error.StackTraceTerm is Cons);

            return error.StackTraceTerm;
        }

        throw new InvalidOperationException(Failure);
    }

    private static async Task VerifyEmpty(ProcessContext context)
    {
        var callback = new FunctionTerm(2, (_, _) => throw new InvalidOperationException(Failure));
        var seed = A(Initial);
        var empty = await Call(
            context,
            callback,
            seed,
            Nil.Value
        );
        Require(empty.Equals(Tuple(Nil.Value, seed)));
        var wrong = new FunctionTerm(1, (_, _) => throw new InvalidOperationException(Failure));
        foreach (Term value in new Term[] { Nil.Value, I(0), A(Marker), List(I(1)) })
        {
            var args = List(wrong, seed, value);
            var trace = await FailureOn(Call(
                context,
                wrong,
                seed,
                value
            ), A(ErlangErrorReasons.FunctionClause));
            Require(trace.Equals(List(Frame(Function, args, MapEntry))));
        }
    }

    private static async Task VerifyOrder(ProcessContext context)
    {
        var visited = new List<Term>();
        var callback = new FunctionTerm(2, (_, args) =>
        {
            visited.Add(args[0]);

            return ValueTask.FromResult<Term>(Tuple(args[1], args[0]));
        });
        var output = await Call(
            context,
            callback,
            A(Initial),
            List(I(3), I(2), I(1))
        );
        Require(visited.SequenceEqual(new Term[] { I(3), I(2), I(1) }));
        Require(output.Equals(Tuple(List(A(Initial), I(3), I(2)), I(1))));
    }

    private static async Task VerifyCallback(ProcessContext context)
    {
        int count = 0;
        var callback = new FunctionTerm(
            2,
            (_, args) =>
        {
            count++;
            if (count == 2)
                throw new ErlangException(Marker);

            return ValueTask.FromResult<Term>(Tuple(args[0], args[1]));
        }
        );
        var malformed = Cons.From([I(1), I(2), I(3)], I(0));
        var trace = await FailureOn(Call(
            context,
            callback,
            Nil.Value,
            malformed
        ), A(Marker));
        Require(count == 2 && trace is Cons first && first.Head.Equals(Frame(Helper, I(3), MapTransform)));
    }

    private static async Task VerifyPair(ProcessContext context)
    {
        var callback = new FunctionTerm(2, (_, args) => ValueTask.FromResult(args[0]));
        var pair = Tuple(I(1), I(2));
        var invalid = Tuple(I(3));
        var malformed = Cons.From([pair, pair, invalid], A(Marker));
        var trace = await FailureOn(
            Call(
                context,
                callback,
                Nil.Value,
                malformed
            ),
            Tuple(A(ErlangErrorReasons.BadMatch), invalid)
        );
        Require(trace.Equals(List(Frame(Helper, I(3), MapTransform), Frame(Helper, I(3), MapContinue))));
    }

    private static async Task VerifyImproper(ProcessContext context)
    {
        var callback = new FunctionTerm(2, (_, args) => ValueTask.FromResult<Term>(Tuple(args[1], args[0])));
        var malformed = Cons.From([I(1), I(2), I(3)], A(Marker));
        var trace = await FailureOn(
            Call(
                context,
                callback,
                Nil.Value,
                malformed
            ),
            A(ErlangErrorReasons.FunctionClause)
        );
        var args = List(callback, I(3), A(Marker));
        Require(trace.Equals(List(Frame(Helper, args, MapHelper), Frame(Helper, I(3), MapContinue))));
    }

    private static async Task VerifyMany(ProcessContext context)
    {
        int count = 0;
        var callback = new FunctionTerm(
            2,
            async (_, args) =>
        {
            if ((count & 31) == 0)
                await Task.Yield();
            Require(args[0].Equals(I(count)) && args[1].Equals(I(count)));
            count++;

            return Tuple(args[0], I(count));
        }
        );
        var input = Cons.From(Enumerable.Range(0, Iterations).Select(i => I(i)));
        var output = await Call(
            context,
            callback,
            I(0),
            input
        );
        Require(count == Iterations && output.Equals(Tuple(input, I(Iterations))));
    }
}
