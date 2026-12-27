// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1996-2025. All Rights Reserved.
// Modified: OTP-29.2.1 gen.erl translated to managed C#.
using static Erlang.GenNames;

namespace Erlang;

internal sealed partial class GenModule
{
    private async ValueTask<Term> StartProcess(Term[] args)
    {
        if (args.Length == 6)
        {
            using var caller = Site(Start, 6, GenLines.StartWhere);
            var existing = await Find(args[2]);
            if (!Is(existing, Undefined))
                return AlreadyRunning(existing);
        }
        var options = args[^1];
        var limit = await Option(TimeoutAtom, options, A(Infinity));
        var spawn = await Option(SpawnOpt, options, Nil.Value);
        var mode = args[1] switch
        {
            Atom { Name: Link } => StartLink,
            Atom { Name: MonitorAtom } => StartMonitor,
            _ => Start
        };
        Term parent = mode == Start ? A(Self) : context.Self;
        Term[] init = [args[0], context.Self, parent, .. args[2..]];
        var result = await InvokeModule(
            ProcLibLibraryNames.Module,
            mode,
            A(GenLibraryNames.Module),
            A(InitIt),
            Cons.From(init),
            limit,
            spawn
        );
        if (mode != StartMonitor)
            return result;
        if (result is not TupleTerm { Items: [var outcome, ReferenceTerm reference] })
            throw Clause(MonitorReturn, [result], GenLines.MonitorReturn);
        if (outcome is TupleTerm { Items: [Atom { Name: Ok }, Pid child] })
            return Term.Tuple(A(Ok), Term.Tuple(child, reference));

        // proc_lib:start_monitor keeps the monitor even on an init failure.
        await context.ReceiveAsync<Term>(t => t is TupleTerm
        {
            Items: [Atom { Name: ProcessMessageTags.MonitorDown }, var id, Atom { Name: ProcessMonitorKinds.Process }, _, _]
        } && id.Equals(reference) ? t : null);

        return outcome!;
    }

    private static Term AlreadyRunning(Term pid) => Term.Tuple(A(Error), Term.Tuple(A(AlreadyStarted), pid));

    private async ValueTask<Term> Initialize(Term[] args)
    {
        Term name = args.Length == 6 ? context.Self : args[3];
        if (args.Length == 7 && !await TryRegister(name))
        {
            var existing = await Find(name);

            return await InvokeModule(
                ProcLibLibraryNames.Module,
                InitFail,
                args[1],
                AlreadyRunning(existing),
                Term.Tuple(A(ErlangExceptionClasses.Exit), A(ProcessExitReasons.Normal))
            );
        }

        return await DynamicCall(
            args[0],
            InitIt,
            args[1],
            args[2],
            name,
            args[^3],
            args[^2],
            args[^1]
        );
    }

    private ValueTask<Term> Find(Term name) => name switch
    {
        TupleTerm { Items: [Atom { Name: Global }, var key] } => InvokeModule(Global, WhereisName, key),
        TupleTerm { Items: [Atom { Name: Via }, var module, var key] } => DynamicCall(module, WhereisName, key),
        TupleTerm { Items: [Atom { Name: Local }, var key] } => Bif(Whereis, key),
        _ => throw At(
            new ErlangException(ErlangErrorReasons.BadArgument),
            Where,
            Term.List(name),
            GenLines.InvalidServer
        )
    };

    private async ValueTask<bool> TryRegister(Term name)
    {
        Term result;
        int line;
        switch (name)
        {
            case TupleTerm { Items: [Atom { Name: Local }, var local] }:
                try
                {
                    await Bif(Register, local, context.Self);

                    return true;
                }
                catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Error)
                {
                    return false;
                }
            case TupleTerm { Items: [Atom { Name: Global }, var global] }:
                line = GenLines.GlobalRegister;
                result = await InvokeModule(
                    Global,
                    RegisterName,
                    global,
                    context.Self
                );
                break;
            case TupleTerm { Items: [Atom { Name: Via }, var module, var key] }:
                line = GenLines.ViaRegister;
                result = await DynamicCall(
                    module,
                    RegisterName,
                    key,
                    context.Self
                );
                break;
            default:
                throw Clause(RegisterName, [name], GenLines.RegisterClause);
        }

        return result switch
        {
            Atom { Name: Yes } => true,
            Atom { Name: No } => false,
            _ => throw Unexpected(
                RegisterName,
                1,
                line,
                result
            )
        };
    }

    private Term ProcessName(Term name) => name switch
    {
        Pid => name,
        TupleTerm { Items: [Atom { Name: Local or Global }, var key] } => key,
        TupleTerm { Items: [Atom { Name: Via }, _, var key] } => key,
        _ => throw Clause(Name, [name], GenLines.NameClause)
    };

    private async ValueTask<Term> UnregisterProcess(Term name)
    {
        switch (name)
        {
            case Pid:
                break;
            case TupleTerm { Items: [Atom { Name: Local }, var local] }:
                try
                {
                    await Bif(Unregister, local);
                }
                catch (ErlangException)
                {
                    // The local unregister operation tolerates a name already gone.
                }
                break;
            case TupleTerm { Items: [Atom { Name: Global }, var global] }:
                await InvokeModule(Global, UnregisterName, global);
                break;
            case TupleTerm { Items: [Atom { Name: Via }, var module, var key] }:
                await DynamicCall(module, UnregisterName, key);
                break;
            default:
                throw Clause(UnregisterName, [name], GenLines.UnregisterClause);
        }

        return A(Ok);
    }

    private async ValueTask<Term> RegisteredProcessName(Term name)
    {
        if (name is Pid)
            return name;
        if (name is TupleTerm { Items: [Atom { Name: Local }, var local] })
        {
            var info = await Bif(ProcessInfo, context.Self, A(RegisteredName));
            if (info is TupleTerm { Items: [Atom { Name: RegisteredName }, var registered] } && registered.Equals(local))
                return local;

            throw StopWith(
                GetProcName,
                1,
                info is Nil ? GenLines.NoLocal : GenLines.WrongLocal,
                A(NotRegistered)
            );
        }
        if (name is TupleTerm { Items: [Atom { Name: Global }, var global] })
        {
            var other = await Find(name);
            if (context.Self.Equals(other))
                return global;

            throw StopWith(
                GetProcName,
                1,
                Is(other, Undefined) ? GenLines.NoGlobal : GenLines.WrongGlobal,
                A(NotGlobal)
            );
        }
        if (name is TupleTerm { Items: [Atom { Name: Via }, var module, var key] })
        {
            var other = await Find(name);
            if (context.Self.Equals(other))
                return key;

            throw StopWith(
                GetProcName,
                1,
                Is(other, Undefined) ? GenLines.NoVia : GenLines.WrongVia,
                Term.Tuple(A(NotVia), module)
            );
        }

        throw Clause(GetProcName, [name], GenLines.ProcNameClause);
    }

    private async ValueTask<Term> Parent()
    {
        var ancestors = await Bif(Get, A(Ancestors));
        if (ancestors is Cons { Head: Pid pid })
            return pid;
        if (ancestors is not Cons { Head: Atom parent })
            throw StopWith(
                GetParent,
                0,
                GenLines.NoParent,
                A(MissingParent)
            );
        var local = await Bif(Whereis, parent);
        if (!Is(local, Undefined))
            return local;
        var global = await InvokeModule(Global, WhereisName, parent);
        if (Is(global, Undefined))
            throw StopWith(
                NameToPid,
                1,
                GenLines.NameAbsent,
                A(MissingName)
            );

        return global;
    }

    private ValueTask<Term> StopProcess(Term[] args)
    {
        if (args.Length == 3 && !IsTimeout(args[2]))
            throw Clause(Stop, args, GenLines.StopClause);
        var reason = args.Length == 1 ? A(ProcessExitReasons.Normal) : args[1];
        var limit = args.Length == 1 ? A(Infinity) : args[2];

        return ForProcess(args[0], pid => InvokeModule(
            ProcLibLibraryNames.Module,
            Stop,
            pid,
            reason,
            limit
        ));
    }

    private async ValueTask<Term> ForProcess(Term process, Func<Term, ValueTask<Term>> action)
    {
        while (process is TupleTerm { Items: [var key, Atom node] } && node.Name == context.Runtime.Node && !Is(key, Global))
            process = key;
        if (process is Pid)
            return await action(process);
        if (process is Atom)
        {
            var target = await Bif(Whereis, process);
            if (target is Pid)
                return await action(target);
            if (Is(target, Undefined))
                throw StopWith(
                    DoForProc,
                    2,
                    GenLines.LookupMissing,
                    A(NoProc)
                );

            throw Unexpected(
                DoForProc,
                2,
                GenLines.Lookup,
                target
            );
        }
        if (process is TupleTerm { Items: [Atom { Name: Global }, _] or [Atom { Name: Via }, _, _] })
        {
            var target = await Find(process);
            if (Is(target, Undefined))
                throw StopWith(
                    DoForProc,
                    2,
                    GenLines.RegistryMissing,
                    A(NoProc)
                );
            if (target is not Pid pid)
                throw Unexpected(
                    DoForProc,
                    2,
                    GenLines.RegistryLookup,
                    target
                );
            try
            {
                return await action(pid);
            }
            catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Exit
                && error.Reason.Equals(Term.Tuple(A(NodeDown), A(pid.Node))))
            {
                throw StopWith(
                    DoForProc,
                    2,
                    GenLines.RegistryLost,
                    A(NoProc)
                );
            }
        }
        if (process is TupleTerm { Items: [_, Atom remote] })
        {
            if (context.Runtime.Node == Nonode)
                throw StopWith(
                    DoForProc,
                    2,
                    GenLines.NodeOffline,
                    Term.Tuple(A(NodeDown), remote)
                );

            return await action(process);
        }
        var callback = new FunctionTerm(1, (_, values) => action(values[0]));

        throw Clause(DoForProc, [process, callback], GenLines.ProcessClause);
    }
}
