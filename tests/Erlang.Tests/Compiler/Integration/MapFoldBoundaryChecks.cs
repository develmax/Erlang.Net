using static Erlang.Term;
using static Erlang.Tests.MapFoldBoundaryNames;

namespace Erlang.Tests;

internal static class MapFoldBoundaryChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Empty, () => Run(VerifyEmpty));
        test(Precedence, () => Run(VerifyPrecedence));
        test(BadContinuation, () => Run(VerifyBadContinuation));
        test(CallbackError, () => Run(VerifyCallbackError));
        test(Long, () => Run(VerifyMany));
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
        Term source
    ) => context.Runtime.Modules.Call(
        context,
        Module,
        Fold,
        [callback, initial, source]
    );

    private static async Task VerifyEmpty(ProcessContext context)
    {
        var callback = new FunctionTerm(CallbackArity, (_, _) => throw new InvalidOperationException(Failure));
        Term seed = Tuple(I(1), I(2));
        Term[] empty = [new MapTerm([]), A(End), new Cons(I(0), new MapTerm([]))];
        foreach (var source in empty)
        {
            var value = await Call(
                context,
                callback,
                seed,
                source
            );
            Require(seed.Equals(value));
        }
    }

    private static async Task Reject(
        ProcessContext context,
        Term callback,
        Term initial,
        Term source,
        bool validArity
    )
    {
        try
        {
            await Call(
                context,
                callback,
                initial,
                source
            );
        }
        catch (ErlangException error)
        {
            Term expected = validArity ? Tuple(A(ErlangErrorReasons.BadMap), source) : A(ErlangErrorReasons.BadArgument);
            Require(error.Reason.Equals(expected));
            var info = new MapTerm([new(A(FormatterModule), A(Formatter))]);
            Term location = List(
                Tuple(A(MapFoldBoundaryNames.File), Term.String(Source)),
                Tuple(A(Line), I(validArity ? BadMapLine : BadArgumentLine)),
                Tuple(A(ErrorInfo), info)
            );
            Term frame = Tuple(
                A(Module),
                A(Fold),
                List(callback, initial, source),
                location
            );
            Require(error.StackTraceTerm.Equals(List(frame)));

            return;
        }

        throw new InvalidOperationException(Failure);
    }

    private static async Task VerifyPrecedence(ProcessContext context)
    {
        var wrong = new FunctionTerm(WrongArity, (_, _) => throw new InvalidOperationException(Failure));
        foreach (Term callback in new Term[] { wrong, A(Invalid) })
        {
            foreach (Term source in new Term[] { A(Invalid), new MapTerm([]), A(End) })
                await Reject(
                    context,
                    callback,
                    I(7),
                    source,
                    false
                );
        }
    }

    private static async Task VerifyBadContinuation(ProcessContext context)
    {
        var calls = new List<Term>();
        var callback = new FunctionTerm(CallbackArity, (_, args) =>
        {
            calls.Add(args[2]);

            return ValueTask.FromResult(args[1]);
        });
        await Reject(
            context,
            callback,
            I(0),
            A(Invalid),
            true
        );
        Require(calls.Count == 0);
        Term source = Tuple(I(1), I(2), Tuple(I(3), I(4), A(Invalid)));
        await Reject(
            context,
            callback,
            I(0),
            source,
            true
        );
        Require(calls.SequenceEqual(new Term[] { I(0), I(2) }));
    }

    private static async Task VerifyCallbackError(ProcessContext context)
    {
        int calls = 0;
        var callback = new FunctionTerm(CallbackArity, (_, _) =>
        {
            calls++;
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        });
        try
        {
            await Call(
                context,
                callback,
                I(0),
                Tuple(I(1), I(2), A(Invalid))
            );
        }
        catch (ErlangException error)
        {
            Require(calls == 1 && error.Reason.Equals(A(ErlangErrorReasons.BadArgument)));
            Require(Cons.Items(error.StackTraceTerm).OfType<TupleTerm>()
                .Any(frame => frame.Items[0].Equals(A(Module)) && frame.Items[1].Equals(A(FoldHelper))));

            return;
        }

        throw new InvalidOperationException(Failure);
    }

    private static async Task VerifyMany(ProcessContext context)
    {
        var map = new MapTerm(Enumerable.Range(0, Iterations).Select(index => new KeyValuePair<Term, Term>(I(index), I(index))));
        int calls = 0;
        var callback = new FunctionTerm(
            CallbackArity,
            (_, args) =>
        {
            Require(args[0].Equals(args[1]) && args[2].Equals(Tuple(I(calls))));
            calls++;

            return ValueTask.FromResult<Term>(Tuple(I(calls)));
        }
        );
        Term result = await Call(
            context,
            callback,
            Tuple(I(0)),
            map
        );
        Require(calls == Iterations && result.Equals(Tuple(I(Iterations))));
    }
}
