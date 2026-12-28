using System.Globalization;
using static Erlang.Tests.OsContractNames;

namespace Erlang.Tests;

internal static partial class OsContract
{
    private static async Task Live(ProcessContext context)
    {
        var vm = context.Runtime;

        ValueTask<Term> Call(string function, params Term[] args) => vm.Modules.Call(
            context,
            Module,
            function,
            args
        );

        var type = await Call(SystemType);
        Require(type is TupleTerm { Items: [Atom, Atom] });
        var version = Environment.OSVersion.Version;
        Require((await Call(SystemVersion)).Equals(Term.Tuple(Term.I(version.Major), Term.I(version.Minor), Term.I(Math.Max(0, version.Build)))));
        Require((await Call(GetPid)).Equals(Term.String(Environment.ProcessId.ToString(CultureInfo.InvariantCulture))));
        var counter = (Integer)await Call(Counter);
        Require(counter.Value > 0 && ((Integer)await Call(Counter)).Value >= counter.Value);
        var converted = (Integer)await Call(Counter, Term.A(Millisecond));
        Require(converted.Value > 0 && ((Integer)await Call(Counter, Term.I(1000))).Value >= converted.Value);
        Require(await Call(Time) is Integer);
        var before = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var current = (Integer)await Call(Time, Term.A(Millisecond));
        var now = (TupleTerm)await Call(Timestamp);
        var after = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var milliseconds = (((Integer)now.Items[0]).Value * 1000000 + ((Integer)now.Items[1]).Value) * 1000
            + ((Integer)now.Items[2]).Value / 1000;
        Require(current.Value >= before && current.Value <= after && milliseconds >= before && milliseconds <= after);

        var environment = await Call(Env);
        var flattened = await Call(GetEnv);
        var expected = Cons.From(Cons.Items(environment).Cast<TupleTerm>().Select(pair =>
            Cons.From(Cons.Items(pair.Items[0]), new Cons(Term.I('='), pair.Items[1]))));
        Require(flattened.Equals(expected));
        await Shell(context);
    }

    private static async Task Shell(ProcessContext context)
    {
        var vm = context.Runtime;
        var host = LocalApplicationHost.Attach(vm) ?? throw new InvalidDataException(Failure);
        var key = Term.A(ShellKey);

        async Task<Term> Initialize()
        {
            Require(await vm.Modules.Call(context, Module, InitShell) is Atom { Name: Ok });

            return await vm.Modules.Call(
                context,
                Persistent,
                Get,
                key
            );
        }

        if (OperatingSystem.IsWindows())
        {
            var variable = Term.String(ShellVariable);
            await vm.Modules.Call(
                context,
                Module,
                SetEnv,
                variable,
                Term.String(Sentinel)
            );
            Require((await Initialize()).Equals(Term.String(Sentinel)));
            await vm.Modules.Call(
                context,
                Module,
                Remove,
                variable
            );
            Require((await Initialize()).Equals(Term.String(DefaultShell)));
        }
        else
            Require(await Initialize() is Cons);

        var descriptor = Term.Tuple(
            Term.A(Application),
            Term.A(Kernel),
            Term.List(Term.Tuple(Term.A(Env), Term.List(Term.Tuple(Term.A(ShellOption), Term.String(Sentinel)))))
        );
        Require(host.Install(descriptor) is Atom { Name: Ok });
        Require((await Initialize()).Equals(Term.String(Sentinel)));
    }
}
