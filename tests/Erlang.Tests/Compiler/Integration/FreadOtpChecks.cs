using M = Erlang.DirectOtpModuleNames;
using N = Erlang.Tests.FreadOtpTestNames;
using static Erlang.Term;

namespace Erlang.Tests;

internal static class FreadOtpChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(N.Owners, VerifySelection);
        test(N.Fields, () => Run(Fields));
        test(N.Radices, () => Run(Radices));
        test(N.Continuation, () => Run(Continuation));
        test(N.Rejection, () => Run(Rejection));
        test(N.Concurrent, Concurrent);
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(N.Failure);
    }

    private static Task<ProcessRuntime> Create()
    {
        var imports = M.Required(M.Name_io_lib_fread);
        Require(imports.Length == N.Dependencies);
        var selection = new RuntimeLibrarySelection(
        [
            RuntimeModuleSelection.Managed(M.Name_io_lib_fread, imports),
            .. imports.Select(entry => RuntimeModuleSelection.Managed(entry))
        ]);

        return ProcessRuntime.CreateWithOptionsAsync(
            selection,
            new RuntimeLibraryStartupOptions { ManagedOnly = true },
            CancellationToken.None
        );
    }

    private static async Task VerifySelection()
    {
        await using var runtime = await Create();
        var selected = runtime.LibrarySelection.Modules;
        Require(selected.Count == N.Dependencies + 1);
        Require(selected.All(row => row.Backend == RuntimeModuleBackend.Managed && row.ManagedAssemblies.Count > 0));
        foreach (var helper in N.Helpers)
            Require(!runtime.Modules.HasExport(M.Name_io_lib_fread, helper.Name, helper.Arity));
        var reader = selected.Single(row => row.Module == M.Name_io_lib_fread);
        Require(reader.Exports.Count == N.Exports);
        foreach (var entry in reader.Exports)
        {
            Require(entry.Name == N.Read && entry.Arity is 2 or 3);
            Require(runtime.Modules.SourceOwner(M.Name_io_lib_fread, N.Read, entry.Arity) is not PreparedBeamImage);
        }
        runtime.AssertManagedOnly();
    }

    private static async Task Run(Func<ProcessContext, Task> verify)
    {
        await using var runtime = await Create();
        await Invoke(runtime, verify);
        runtime.AssertManagedOnly();
    }

    private static async Task Invoke(ProcessRuntime runtime, Func<ProcessContext, Task> verify)
    {
        await using var caller = new RuntimeNodeFoundationHostActor(runtime);
        await caller.InvokeAsync(async context =>
        {
            await verify(context);

            return true;
        });
    }

    private static ValueTask<Term> Read(ProcessContext context, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            M.Name_io_lib_fread,
            N.Read,
            arguments
        );

    private static Term Value(Term field, string rest) => Tuple(A(N.Success), List(field), Term.String(rest));

    private static Term Error(string tag) => Tuple(A(N.Error), Tuple(A(N.Read), A(tag)));

    private static async Task Fields(ProcessContext context)
    {
        var ignored = await Read(context, Term.String("~*d ~3c"), Term.String("123 ABCx"));
        Require(ignored.Equals(Value(Term.String("ABC"), "x")));
        var unicode = await Read(context, Term.String("~ts"), Term.String("\U0001F600! x"));
        Require(unicode.Equals(Value(Term.String("\U0001F600!"), " x")));
        Require((await Read(context, Term.String("~3c"), Term.String("a"))).Equals(Error(N.CharacterError)));
        Require((await Read(context, Term.String("~z"), Term.String("123"))).Equals(Error(N.FormatError)));
        Require((await Read(context, Term.String("~d"), Term.String("+"))).Equals(Error(N.IntegerError)));
        Require((await Read(context, Term.String("~d"), A(N.EndOfFile))).Equals(A(N.EndOfFile)));
    }

    private static async Task Radices(ProcessContext context)
    {
        var format = Term.String("~#");
        Require((await Read(context, format, Term.String("2#101?x"))).Equals(Value(I(5), "?x")));
        Require((await Read(context, format, Term.String("36#Z!"))).Equals(Value(I(35), "!")));
        Require((await Read(context, format, Term.String("1#0"))).Equals(Error(N.BasedError)));
        Require((await Read(context, format, Term.String("37#z"))).Equals(Error(N.BasedError)));
    }

    private static async Task Continuation(ProcessContext context)
    {
        var format = Term.String("~d");
        var first = await Read(
            context,
            List(),
            Term.String("123"),
            format
        );
        var state = Tuple(
            format,
            Term.String("321"),
            I(0),
            List()
        );
        Require(first.Equals(Tuple(A(N.More), state)));
        var actual = ((TupleTerm)first).Items[1];
        var result = Tuple(A(N.Success), List(I(123)));
        var tail = await Read(
            context,
            actual,
            Term.String("\nleft"),
            A(N.Ignored)
        );
        Require(tail.Equals(Tuple(A(N.Done), result, Term.String("left"))));
        var end = await Read(
            context,
            actual,
            A(N.EndOfFile),
            A(N.Ignored)
        );
        Require(end.Equals(Tuple(A(N.Done), result, List())));
        var complete = await Read(
            context,
            List(),
            Term.String("123\r\nxx"),
            format
        );
        Require(complete.Equals(Tuple(A(N.Done), result, Term.String("xx"))));
        Require(actual.Equals(state));
    }

    private static async Task Rejection(ProcessContext context)
    {
        Term[] args = [A(N.Malformed), List(), List()];
        try
        {
            await Read(context, args);
            throw new InvalidOperationException(N.Failure);
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == ErlangExceptionClasses.Error && error.Reason.Equals(A(N.Clause)));
            var file = Tuple(A(N.SourceFile), Term.String(N.Filename));
            var line = Tuple(A(N.SourceLine), I(N.ContinuationLine));
            var expected = Tuple(
                A(M.Name_io_lib_fread),
                A(N.Read),
                Cons.From(args),
                List(file, line)
            );
            Require(Cons.Items(error.StackTraceTerm).First().Equals(expected));
        }
    }

    private static async Task Concurrent()
    {
        await using var runtime = await Create();
        var calls = Enumerable.Range(1, N.Workers).Select(number => Invoke(runtime, context => ReadInParts(context, number)));
        await Task.WhenAll(calls);
        runtime.AssertManagedOnly();
    }

    private static async Task ReadInParts(ProcessContext context, int number)
    {
        var digits = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var first = await Read(
            context,
            List(),
            Term.String(digits),
            Term.String("~d")
        );
        if (first is not TupleTerm { Items: [var tag, var state] } || !tag.Equals(A(N.More)))
            throw new InvalidOperationException(N.Failure);
        await Task.Yield();
        var done = await Read(
            context,
            state,
            A(N.EndOfFile),
            A(N.Ignored)
        );
        Require(done.Equals(Tuple(A(N.Done), Tuple(A(N.Success), List(I(number))), List())));
    }
}
