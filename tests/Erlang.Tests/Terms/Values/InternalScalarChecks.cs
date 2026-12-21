using System.Diagnostics;
using System.Reflection;
using System.Text;
using Erlang;

namespace Erlang.Tests;

internal static class InternalScalarChecks
{
    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(InternalScalarNames.Failure);
    }

    private static ErlangFunction? Capture(
        ProcessRuntime? owner,
        string module,
        string function,
        int arity
    )
    {
        Type type = typeof(ProcessRuntime).Assembly.GetType(InternalScalarNames.RuntimeType, true)!;
        MethodInfo method = type.GetMethod(InternalScalarNames.CaptureMethod, BindingFlags.Static | BindingFlags.NonPublic)!;
        object?[] arguments = [owner, module, function, arity, null];
        bool captured = (bool)method.Invoke(null, arguments)!;

        return captured ? (ErlangFunction)arguments[4]! : null;
    }

    internal static async Task Integers()
    {
        await using var runtime = new ProcessRuntime(2);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        ErlangFunction binary = Capture(
            runtime,
            InternalScalarNames.ModuleName,
            InternalScalarNames.BinaryInteger,
            2
        )!;
        ErlangFunction list = Capture(
            runtime,
            InternalScalarNames.ModuleName,
            InternalScalarNames.ListInteger,
            2
        )!;
        Term tail = Term.A(InternalScalarNames.Tail);
        Term remainder = Term.List(Term.I('x'));
        Term input = new Cons(Term.I('1'), new Cons(Term.I('2'), remainder));
        await actor.InvokeAsync(async context =>
        {
            Require((await binary(context, [new BitString(Encoding.ASCII.GetBytes("-00123")), Term.I(10)])).Equals(Term.I(-123)));
            Require((await binary(context, [new BitString(Encoding.ASCII.GetBytes(new string('x', 18))), Term.I(10)])).Equals(Term.A(InternalScalarNames.Big)));
            Require((await binary(context, [new BitString([0x80], 1), Term.I(10)])).Equals(Term.A(InternalScalarNames.BadArgument)));
            Require((await list(context, [Nil.Value, tail])).Equals(Term.A(InternalScalarNames.NoInteger)));
            Require((await list(context, [tail, tail])).Equals(Term.A(InternalScalarNames.NotList)));
            Require((await list(context, [Term.List(Term.I('1')), tail])).Equals(Term.A(InternalScalarNames.BadArgument)));
            var result = (TupleTerm)await list(context, [input, Term.I(10)]);
            Require(result.Items[0].Equals(Term.I(12)) && ReferenceEquals(result.Items[1], remainder));
            Require((await list(context, [new Cons(Term.I('0'), tail), Term.I(10)])).Equals(Term.Tuple(Term.I(0), tail)));
            Require((await list(context, [Term.List(Term.I('0'), tail), Term.I(10)])).Equals(Term.A(InternalScalarNames.NoInteger)));
            Require((await list(context, [Term.List(Term.I(304), Term.I(305), Term.I(306)), Term.I(10)])).Equals(Term.Tuple(Term.I(12), Nil.Value)));
            Require((await list(context, [Term.List(Term.I(-208), Term.I(-207)), Term.I(10)])).Equals(Term.Tuple(Term.I(1), Nil.Value)));
            Require((await list(context, [Cons.From(Enumerable.Repeat<Term>(Term.I('1'), 18)), Term.I(10)])).Equals(Term.A(InternalScalarNames.Big)));

            return Nil.Value;
        });
    }

    internal static async Task Ownership()
    {
        await using var runtime = new ProcessRuntime(2);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Require(Capture(
            null,
            InternalScalarNames.ModuleName,
            InternalScalarNames.TimeUnit,
            0
        ) is null);
        Require(Capture(
            runtime,
            InternalScalarNames.OtherModule,
            InternalScalarNames.TimeUnit,
            0
        ) is null);
        Require(Capture(
            runtime,
            InternalScalarNames.ModuleName,
            InternalScalarNames.TimeUnit,
            1
        ) is null);
        Require(Capture(
            runtime,
            InternalScalarNames.ModuleName,
            InternalScalarNames.OtherFunction,
            0
        ) is null);
        Require(!runtime.Modules.HasExport(InternalScalarNames.ModuleName, InternalScalarNames.TimeUnit, 0));
        ErlangFunction unit = Capture(
            runtime,
            InternalScalarNames.ModuleName,
            InternalScalarNames.TimeUnit,
            0
        )!;
        ErlangFunction performance = Capture(
            runtime,
            InternalScalarNames.ModuleName,
            InternalScalarNames.PerformanceUnit,
            0
        )!;
        await actor.InvokeAsync(async context =>
        {
            Term expected = await runtime.Modules.Call(
                context,
                InternalScalarNames.ErlangModule,
                InternalScalarNames.ConvertUnit,
                Term.I(1),
                Term.A(InternalScalarNames.Second),
                Term.A(InternalScalarNames.Native)
            );
            Require((await unit(context, [])).Equals(expected));
            Require((await performance(context, [])).Equals(new Integer(OperatingSystem.IsWindows()
                ? ClockUnitNames.NanosecondsPerSecond : Stopwatch.Frequency)));

            return Nil.Value;
        });
        Require(!runtime.Modules.HasExport(InternalScalarNames.ModuleName, InternalScalarNames.TimeUnit, 0));
        await using var foreign = new ProcessRuntime(2);
        await using var foreignActor = new RuntimeNodeFoundationHostActor(foreign);
        bool refused = false;
        try
        {
            await foreignActor.InvokeAsync(async context => await unit(context, []));
        }
        catch (InvalidOperationException)
        {
            refused = true;
        }
        Require(refused);
    }
}
