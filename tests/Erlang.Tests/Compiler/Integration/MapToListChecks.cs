using static Erlang.Term;
using static Erlang.Tests.MapToListNames;

namespace Erlang.Tests;

internal static class MapToListChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Empty, () => Run(VerifyEmpty));
        test(Exact, () => Run(VerifyExact));
        test(Ordered, () => Run(VerifyKeys));
        test(Large, () => Run(VerifyLarge));
        test(Invalid, () => Run(VerifyInvalid));
        test(Broken, () => Run(VerifyTail));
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

    private static ValueTask<Term> Call(ProcessContext context, Term source)
        => context.Runtime.Modules.Call(
            context,
            Module,
            ToList,
            [source]
        );

    private static async Task VerifyEmpty(ProcessContext context)
    {
        var empty = new MapTerm([]);
        Require(await Call(context, empty) is Nil);
        Require(await Call(context, A(End)) is Nil);
        Require(await Call(context, new Cons(I(0), empty)) is Nil);
    }

    private static async Task VerifyExact(ProcessContext context)
    {
        var number = new FloatTerm(1.0);
        var map = new MapTerm([new(I(1), I(10)), new(number, I(20))]);
        var pairs = Cons.Items(await Call(context, map)).ToArray();
        Require(pairs.Length == 2);
        Require(pairs.Contains(Tuple(I(1), I(10))));
        Require(pairs.Contains(Tuple(number, I(20))));
    }

    private static async Task VerifyKeys(ProcessContext context)
    {
        var map = new MapTerm([new(I(1), I(10)), new(I(2), I(20))]);
        Term state = new Cons(List(I(2), I(2), I(1)), map);
        Term pair = Tuple(I(2), I(20));
        Require((await Call(context, state)).Equals(List(pair, pair, Tuple(I(1), I(10)))));
        Require((await Call(context, Tuple(I(0), I(5), state))).Equals(List(
            Tuple(I(0), I(5)),
            pair,
            pair,
            Tuple(I(1), I(10))
        )));
    }

    private static async Task VerifyLarge(ProcessContext context)
    {
        var map = new MapTerm(Enumerable.Range(1, LargeSize).Select(index =>
            new KeyValuePair<Term, Term>(I(index), I(-index))));
        var pairs = await Call(context, map);
        Require(Cons.Items(pairs).Count() == LargeSize);
        Require(pairs.Equals(await Call(context, new Cons(I(0), map))));
    }

    private static async Task VerifyInvalid(ProcessContext context)
    {
        await CheckError(context, Nil.Value);
        await CheckError(context, A(Bad));
        await CheckError(context, new Cons(I(-1), new MapTerm([])));
    }

    private static async Task VerifyTail(ProcessContext context)
    {
        await CheckError(context, Tuple(I(1), I(2), A(Bad)));
        await CheckError(context, Tuple(I(1), I(2), Tuple(I(3), I(4), A(Bad))));
        await CheckError(context, Tuple(I(1), I(2), new Cons(List(I(4)), new MapTerm([]))));
    }

    private static async Task CheckError(ProcessContext context, Term source)
    {
        try
        {
            await Call(context, source);
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == ErlangExceptionClasses.Error);
            Require(error.Reason.Equals(Tuple(A(ErlangErrorReasons.BadMap), source)));
            var info = new MapTerm([new(A(FormatterModule), A(Formatter))]);
            Term location = List(
                Tuple(A(MapToListNames.File), Term.String(Source)),
                Tuple(A(Line), I(ErrorLine)),
                Tuple(A(ErrorInfo), info)
            );
            Require(error.StackTraceTerm.Equals(List(Tuple(
                A(Module),
                A(ToList),
                List(source),
                location
            ))));

            return;
        }

        throw new InvalidOperationException(Failure);
    }
}
