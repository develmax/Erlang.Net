using System.Numerics;
using static Erlang.Term;
using static Erlang.Tests.TraceControlWordTestNames;

namespace Erlang.Tests;

internal static class TraceControlWordChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Boundary, Bounds);
        test(Concurrent, ConcurrentExchange);
        test(Trial, MatchSpecTest);
        test(Live, TraceActions);
    }

    private static ProcessRuntime Create() => new(new ProcessRuntimeOptions { ManagedOnly = true });

    private static ValueTask<Term> Call(ProcessContext context, string function, params Term[] arguments) =>
        context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            function,
            arguments
        );

    private static ValueTask<Term> Read(ProcessContext context) => Call(context, SequenceTraceNames.SystemInfo, A(Selector));

    private static ValueTask<Term> Exchange(ProcessContext context, Term value) => Call(
        context,
        SequenceTraceNames.SystemFlag,
        A(Selector),
        value
    );

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failed);
    }

    private static async Task Bounds()
    {
        await using var runtime = Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term previous = I(0);
            Require(previous.Equals(await Read(context)));
            for (int bit = 0; bit < 32; bit++)
            {
                Term current = I(1L << bit);
                Require(previous.Equals(await Exchange(context, current)));
                Require(current.Equals(await Read(context)));
                previous = current;
            }
            Require(previous.Equals(await Exchange(context, I(uint.MaxValue))));
            foreach (Term invalid in new Term[] { I(-1), I(High * 2), new Integer(BigInteger.One << 128), new FloatTerm(0), A(Unknown), Nil.Value })
                await InvalidFlag(
                    context,
                    A(Selector),
                    invalid,
                    false
                );
            await InvalidFlag(
                context,
                A(Unknown),
                I(1),
                true
            );
            await InvalidFlag(
                context,
                I(1),
                A(Unknown),
                true
            );
            await InvalidFlag(
                context,
                A(TimeOffset),
                A(Unknown),
                true
            );
            await InvalidFlag(
                context,
                A(Scheduling),
                A(Unknown),
                false
            );
            Require(I(uint.MaxValue).Equals(await Exchange(context, I(0))));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task InvalidFlag(
        ProcessContext context,
        Term selector,
        Term value,
        bool badOption
    )
    {
        try
        {
            await Call(
                context,
                SequenceTraceNames.SystemFlag,
                selector,
                value
            );
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == ErlangExceptionClasses.Error && error.Reason.Equals(A(ErlangErrorReasons.BadArgument)));
            var fields = new List<KeyValuePair<Term, Term>> { new(A(ProcessTraceNames.ErrorModule), A(ProcessTraceNames.ErrorFormatter)) };
            if (badOption)
                fields.Add(new(A(ProcessTraceNames.Cause), A(ProcessTraceNames.BadOption)));
            Term expected = Tuple(
                A(ErlangModuleNames.Module),
                A(SequenceTraceNames.SystemFlag),
                List(selector, value),
                List(Tuple(A(ErlangErrorMetadataNames.ErrorInfo), new MapTerm(fields)))
            );
            Require(error.StackTraceTerm is Cons first && first.Head.Equals(expected));
            Require(I(uint.MaxValue).Equals(await Read(context)));

            return;
        }

        throw new InvalidOperationException(Failed);
    }

    private static async Task ConcurrentExchange()
    {
        await using var runtime = Create();
        await using var other = Create();
        await using var observer = new RuntimeNodeFoundationHostActor(runtime);
        await using var isolated = new RuntimeNodeFoundationHostActor(other);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var previous = new Term[Writers];
        var writers = Enumerable.Range(0, Writers).Select(index => runtime.Spawn(async context =>
        {
            await start.Task;
            previous[index] = await Exchange(context, I(index + 1));

            return Nil.Value;
        })).ToArray();
        start.SetResult();
        Term[] exits = await Task.WhenAll(writers.Select(writer => writer.Completion)).WaitAsync(ProcessTraceHostParameters.Timeout);
        Require(exits.All(exit => exit.Equals(A(ProcessExitReasons.Normal))));

        // Each unique write links to exactly one predecessor. Follow all writes back to zero.
        Term last = await observer.InvokeAsync(context => Read(context).AsTask());
        var visited = new HashSet<Term>();
        while (last is Integer integer && integer.Value > 0 && integer.Value <= Writers)
        {
            Require(visited.Add(last));
            last = previous[(int)integer.Value - 1];
        }
        Require(visited.Count == Writers && I(0).Equals(last));
        Require(I(0).Equals(await isolated.InvokeAsync(context => Read(context).AsTask())));
        runtime.AssertManagedOnly();
        other.AssertManagedOnly();
    }

    private static async Task MatchSpecTest()
    {
        await using var runtime = Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            ValueTask<Term> Run(Term guards, Term expression) => Call(
                context,
                MatchSpecNames.Test,
                Nil.Value,
                List(Tuple(A(MatchSpecNames.Wildcard), guards, List(Tuple(A(MatchSpecNames.Message), expression)))),
                A(MatchSpecNames.Trace)
            );

            Term read = Tuple(A(Get));
            Term write = Tuple(A(Set), I(uint.MaxValue));
            Term invalid = Tuple(A(Set), I(-1));
            Term guard = List(Tuple(A(ExactEqual), read, I(Initial)));
            Require(I(0).Equals(await Exchange(context, I(Initial))));
            Term values = Tuple(
                I(Initial),
                I(Initial),
                A(MatchSpecNames.Exit),
                I(Initial)
            );
            Term expected = Tuple(
                A(MatchSpecNames.Ok),
                values,
                Nil.Value,
                Nil.Value
            );
            Require(expected.Equals(await Run(guard, Tuple(Tuple(
                read,
                write,
                invalid,
                read
            )))));
            Term error = A(ErlangExceptionClasses.Error);
            Require(Tuple(error, List(Tuple(error, Term.String(GuardError)))).Equals(await Run(List(write), read)));
            Require(I(Initial).Equals(await Read(context)));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task TraceActions()
    {
        await using var runtime = Create();
        runtime.Modules.Register(
            Module,
            Function,
            1,
            (_, arguments) => ValueTask.FromResult(arguments[0])
        );
        await using var collector = new RuntimeNodeFoundationHostActor(runtime);
        await using var worker = new RuntimeNodeFoundationHostActor(runtime);
        await collector.InvokeAsync(async context =>
        {
            Term read = Tuple(A(Get));
            Term set = Tuple(A(Set), I(High));
            Term increment = Tuple(A(Set), Tuple(A(Add), read, I(1)));
            Term message = A(MatchSpecNames.Message);
            Term pattern = List(
                Tuple(List(I(1)), Nil.Value, List(Tuple(message, set))),
                Tuple(List(I(2)), Nil.Value, List(Tuple(message, Tuple(A(Set), I(-1))))),
                Tuple(A(MatchSpecNames.Wildcard), List(Tuple(A(Greater), read, I(0))), List(increment, Tuple(message, read)))
            );
            Term mfa = Tuple(A(Module), A(Function), I(1));
            Require(I(1).Equals(await Call(
                context,
                ProcessTraceNames.Pattern,
                mfa,
                pattern
            )));
            Pid pid = worker.Process.Pid;
            Term flags = List(A(ProcessTraceNames.Call), Tuple(A(ProcessTraceNames.Tracer), context.Self));
            Require(I(1).Equals(await Call(
                context,
                ProcessTraceNames.Configure,
                pid,
                CoreModules.Boolean(true),
                flags
            )));
            for (int index = 0; index <= 3; index++)
            {
                Term argument = I(index);
                Term result = await worker.InvokeAsync(other => runtime.Modules.Call(
                    other,
                    Module,
                    Function,
                    argument
                ).AsTask());
                Require(argument.Equals(result));
            }
            Term[] expected = [I(0), A(MatchSpecNames.Exit), I(High + 1)];
            for (int index = 0; index < expected.Length; index++)
            {
                Term called = Tuple(A(Module), A(Function), List(I(index + 1)));
                Term record = Tuple(
                    A(ProcessTraceNames.Message),
                    pid,
                    A(ProcessTraceNames.Call),
                    called,
                    expected[index]
                );
                Require(record.Equals(await context.ReceiveAsync<Term>(value => value, ProcessTraceHostParameters.Timeout)));
            }
            Require(I(High + 1).Equals(await Read(context)));

            return true;
        });
        runtime.AssertManagedOnly();
    }
}
