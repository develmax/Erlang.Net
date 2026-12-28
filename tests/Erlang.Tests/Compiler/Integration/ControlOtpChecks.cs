using M = Erlang.DirectOtpModuleNames;
using S = Erlang.Tests.LinkedOtpTestNames;
using static Erlang.Tests.GenContractNames;
using static Erlang.Tests.ControlOtpTestNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static class ControlOtpChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Requires, VerifyOwners);
        test(BitTypes, () => WithModules(Units));
        test(BadTypes, () => WithModules(InvalidTypes));
        test(Limits, () => WithModules(Ranges));
        test(Callback, () => WithModules(Reports));
        test(App, () => WithModules(Lifecycle));
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(ControlOtpTestNames.Failure);
    }

    private static Task<ProcessRuntime> Create()
    {
        var choices = M.Control.Append(M.Name_ftp_sup)
            .Select(name => RuntimeModuleSelection.Managed(name, M.Required(name))).ToList();
        foreach (string name in Dependencies.Append(S.Supervisor).Append(Ets))
            choices.Add(RuntimeModuleSelection.Managed(name));

        return ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection(choices),
            new RuntimeLibraryStartupOptions { ManagedOnly = true },
            CancellationToken.None
        );
    }

    private static async Task WithModules(Func<ProcessContext, Task> test)
    {
        await using var runtime = await Create();
        await using var caller = new RuntimeNodeFoundationHostActor(runtime);
        await caller.InvokeAsync(async context =>
        {
            await test(context);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static ValueTask<Term> Invoke(
        ProcessContext context,
        string module,
        string function,
        params Term[] args
    ) => context.Runtime.Modules.Call(
        context,
        module,
        function,
        args
    );

    private static async Task VerifyOwners()
    {
        Require(M.Control.Length == Count);
        Require(M.Required(M.Name_erl_bits) is [ErlangModule]);
        Require(M.Required(M.Name_ftp_app) is [M.Name_ftp_sup]);
        Require(M.Required(M.Name_megaco_config_misc) is []);
        Require(M.Required(M.Name_snmpa_error) is [Ets]);
        foreach (string module in M.Control.Where(name => M.Required(name).Length != 0))
        {
            try
            {
                RuntimeModuleSelection.Managed(module);
                throw new InvalidOperationException(ControlOtpTestNames.Failure);
            }
            catch (ArgumentException)
            {
                Require(M.Imports(module).Length == 1);
            }
        }

        await using var runtime = await Create();
        var selected = runtime.LibrarySelection.Modules.Where(row => M.Control.Contains(row.Module, StringComparer.Ordinal)).ToArray();
        Require(selected.Length == Count && selected.Sum(row => row.Exports.Count) == Exports);
        Require(!runtime.Modules.HasExport(M.Name_erl_bits, SetHelper, 1));
        Require(!runtime.Modules.HasExport(M.Name_snmpa_error, Report, 3));
        runtime.AssertManagedOnly();
    }

    private static async Task Units(ProcessContext context)
    {
        const string module = M.Name_erl_bits;
        Term input = Cons.From(Enumerable.Repeat<Term>(A(IntegerType), TypeLength));
        Term record = Tuple(
            A(BitType),
            A(IntegerType),
            I(1),
            A(Unsigned),
            A(Big)
        );
        Term expected = Tuple(A(Ok), I(8), record);
        Require((await Invoke(
            context,
            module,
            SetType,
            A(Default),
            input
        )).Equals(expected));
        Term values = List(
            A(IntegerType),
            Tuple(A(Unit), I(1)),
            A(Unsigned),
            A(Big)
        );
        Require((await Invoke(
            context,
            module,
            AsList,
            record
        )).Equals(values));
        Term conflict = Tuple(A(Error), Tuple(
            A(TypeMismatch),
            I(1),
            I(8),
            String(Unit)
        ));
        Require((await Invoke(
            context,
            module,
            SetType,
            A(Default),
            List(A(Bytes), A(Bits))
        )).Equals(conflict));
    }

    private static async Task InvalidTypes(ProcessContext context)
    {
        const string module = M.Name_erl_bits;
        var invalid = A(S.Invalid);
        try
        {
            await Invoke(
                context,
                module,
                AsList,
                invalid
            );
            throw new InvalidOperationException(ControlOtpTestNames.Failure);
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == ErlangExceptionClasses.Error);
            Require(error.Reason.Equals(Tuple(A(BadRecord), invalid)));
        }
        try
        {
            await Invoke(
                context,
                module,
                SetType,
                A(Default),
                invalid
            );
            throw new InvalidOperationException(ControlOtpTestNames.Failure);
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == ErlangExceptionClasses.Error);
            Require(error.Reason.Equals(A(ErlangErrorReasons.FunctionClause)));
            Require(Cons.Items(error.StackTraceTerm).ToArray() is
            [
                TupleTerm { Items: [Atom { Name: module }, Atom { Name: SetHelper }, Cons, _] },
                TupleTerm { Items: [Atom { Name: module }, Atom { Name: SetType }, Integer, _] }
            ]);
        }
    }

    private static async Task Ranges(ProcessContext context)
    {
        const string module = M.Name_megaco_config_misc;
        var limit = A(Infinity);
        var maximum = new Integer(System.Numerics.BigInteger.One << 117);
        Require((await Invoke(
            context,
            module,
            VerifyInt,
            limit,
            I(-1),
            limit
        )).Equals(A(True)));
        Require((await Invoke(
            context,
            module,
            VerifyStrictInt,
            limit,
            I(-1),
            limit
        )).Equals(A(False)));
        Require((await Invoke(
            context,
            module,
            VerifyStrictInt,
            maximum,
            I(-1),
            maximum
        )).Equals(A(True)));
        Require((await Invoke(
            context,
            module,
            VerifyStrictInt,
            maximum,
            I(0),
            I(long.MaxValue)
        )).Equals(A(False)));
        Require((await Invoke(
            context,
            module,
            VerifyUInt,
            I(-1),
            limit
        )).Equals(A(False)));
    }

    private static async Task Reports(ProcessContext context)
    {
        const string module = M.Name_snmpa_error;
        var table = A(Table);
        var marker = A(Mark);
        var empty = Nil.Value;
        Require((await Invoke(
            context,
            module,
            Config,
            marker,
            empty
        )).Equals(A(Ok)));
        Require((await Invoke(
            context,
            Ets,
            New,
            table,
            List(A(Named))
        )).Equals(table));
        try
        {
            var setting = Tuple(A(Setting), A(Handler));
            Require((await Invoke(
                context,
                Ets,
                Insert,
                table,
                setting
            )).Equals(A(True)));
            context.Runtime.Modules.Register(
                Handler,
                User,
                2,
                (_, args) => throw new ErlangException(Tuple(args[0], args[1]), ErlangExceptionClasses.Throw)
            );
            context.Runtime.Modules.Register(
                Handler,
                Config,
                2,
                (_, args) => throw new ErlangException(Tuple(args[1], args[0]), ErlangExceptionClasses.Exit)
            );
            Require((await Invoke(
                context,
                module,
                User,
                marker,
                empty
            )).Equals(Tuple(marker, empty)));
            Term exit = Tuple(A(ProcessMessageTags.LinkedExit), Tuple(empty, marker));
            Require((await Invoke(
                context,
                module,
                Config,
                marker,
                empty
            )).Equals(exit));
        }
        finally
        {
            Require((await Invoke(
                context,
                Ets,
                Delete,
                table
            )).Equals(A(True)));
        }
    }

    private static async Task Lifecycle(ProcessContext context)
    {
        const string module = M.Name_ftp_app;
        var start = await Invoke(
            context,
            module,
            Start,
            A(Normal),
            Nil.Value
        );
        if (start is not TupleTerm { Items: [Atom { Name: Ok }, Pid pid] })
            throw new InvalidOperationException(ControlOtpTestNames.Failure);
        try
        {
            Require(context.Runtime.WhereIs(M.Name_ftp_sup).Equals(pid));
            Term duplicate = Tuple(A(Error), Tuple(A(AlreadyStarted), pid));
            Require((await Invoke(
                context,
                module,
                Start,
                A(Normal),
                Nil.Value
            )).Equals(duplicate));
            Require((await Invoke(
                context,
                module,
                Stop,
                pid
            )).Equals(A(Ok)));
            Require(context.Runtime.IsAlive(pid));
        }
        finally
        {
            Require((await Invoke(
                context,
                S.Supervisor,
                Stop,
                pid
            )).Equals(A(Ok)));
            Require(!context.Runtime.IsAlive(pid));
        }
    }
}
