// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using D = Erlang.DiskLogStorageNames;
using F = Erlang.LocalFileNames;
using K = Erlang.FileProtocol;
using N = Erlang.DiskLogReadNames;
using S = Erlang.DiskLogServiceNames;
using E = Erlang.RuntimeEtsFacetNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class DiskLogService(ProcessContext context)
{
    internal static void Register(ModuleRegistry registry, bool server)
    {
        DiskLogRead.Register(registry, server ? RuntimeManagedLibraryStage456.DiskLogLookup : RuntimeManagedLibraryStage456.DiskLogReader);
        string module = server ? N.Server : N.Log;
        string source = server ? N.ServerSource : N.LogSource;
        var exports = server ? S.ServerCalls : S.LogCalls;
        registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            foreach (var (function, arity, line) in exports)
                target.RegisterReviewedManagedLibrary789(
                    module,
                    function,
                    arity,
                    (caller, args) => new DiskLogService(caller).Invoke(
                        module,
                        source,
                        function,
                        line,
                        args
                    )
                );
        }));
    }

    private async ValueTask<Term> Invoke(
        string module,
        string source,
        string function,
        int line,
        IReadOnlyList<Term> args
    )
    {
        using var tail = context.EnterSourceTailCall(module, function);

        ErlangException Clause() => FileSource.Error(
            context,
            function,
            args,
            A(ErlangErrorReasons.FunctionClause),
            line,
            module: module,
            source: source
        );

        if (module == N.Server) return await Server(function, args, Clause);
        switch (function)
        {
            case F.Start:
            case S.All:
                return await Call(N.Server, function);
            case S.PidName:
                _ = await Call(N.Server, F.Start);
                var found = await Call(
                    E.Module,
                    E.Lookup,
                    A(S.Pids),
                    args[0]
                );

                return found switch
                {
                    Nil => Undefined,
                    Cons { Head: TupleTerm { Items: [_, var name] }, Tail: Nil } => Success(name),
                    _ => throw Choice(found)
                };
            case F.Open:
                return await Call(N.Server, function, await Check(args[0]));
            case S.OpenFiles:
                var checkedOptions = await Check(args[0]);

                return IsError(checkedOptions) ? checkedOptions : await OpenFiles(DiskLogOptions.Read(Require(checkedOptions)));
            case S.CloseFiles:
                if (!DiskLogEntry.IsRecord(args[0])) throw Choice(args[0]);

                return await CloseFiles(DiskLogEntry.Read(args[0]));
            case S.DoLog:
                var bytes = await Runtime(K.IolistSize, args[1]);

                return await Log(DiskLogEntry.Read(args[0]), args[1], bytes);
            case S.DoSync:
                if (!DiskLogEntry.IsRecord(args[0])) throw Clause();

                return await Flush(DiskLogEntry.Read(args[0]), true);
            case S.DoInfo:
                if (!DiskLogEntry.IsRecord(args[0])) throw Match(args[0]);

                return await Info(DiskLogEntry.Read(args[0]), args[1]);
            case S.FormatError:
                return await FormatError(args[0]);
            case S.StartLog:
                return Success(await Call(
                    ProcLibLibraryNames.Module,
                    S.SpawnLink,
                    A(N.Log),
                    A(S.Init),
                    Term.List(context.Self, args[0])
                ));
            case S.InternalOpen:
                return await new DiskLogRead(context).SendRequest(args[0], T(A(S.InternalOpen), args[1]));
            case S.Init:
                _ = await Runtime(S.Flag, A(S.TrapExit), A(K.True));

                return await Loop(DiskLogState.Create(args[0], args[1]));
            case S.Continue:
                return await Loop(DiskLogState.Read(args[2]));
            case S.TerminateSystem:
                _ = await Stop(DiskLogState.Read(args[3]));

                throw Exit(args[0]);
            case S.ChangeSystem:
                return Success(args[0]);
            default:
                return await Client(function, args);
        }
    }

    private ValueTask<Term> Call(string module, string function, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            module,
            function,
            args
        );

    private ValueTask<Term> Store(string function, params Term[] args) => Call(D.Module, function, args);

    private ValueTask<Term> File(string function, params Term[] args) => Call(FileModule.Name, function, args);

    private ValueTask<Term> Runtime(string function, params Term[] args) => Call(K.Erlang, function, args);

    private ValueTask<Term> Lists(string function, params Term[] args) => Call(ListModuleNames.Module, function, args);

    private static TupleTerm T(params Term[] terms) => Term.Tuple(terms);

    private static Atom Undefined => A(D.Undefined);

    private static Atom None => A(D.None);

    private static Atom Ok => A(K.Ok);

    private static Term Empty => Nil.Value;

    private static TupleTerm Success(Term value) => T(Ok, value);

    private static TupleTerm Error(Term reason) => T(A(K.Error), reason);

    private static TupleTerm Failure(string reason, Term name) => Error(T(A(reason), name));

    private static bool IsOk(Term value) => value is Atom { Name: K.Ok };

    private static bool IsError(Term value) => value is TupleTerm { Items: [Atom { Name: K.Error }, _] };

    private static bool IsBoolean(Term value) => value is Atom { Name: K.True or D.False };

    private static Atom Boolean(bool value) => A(value ? K.True : D.False);

    private static Integer Number(BigInteger value) => new(value);

    private static BigInteger Value(Term value) => value is Integer n
        ? n.Value : throw new ErlangException(ErlangErrorReasons.BadArithmetic);

    private static ErlangException Exit(Term reason) => new(reason, ErlangExceptionClasses.Exit);

    private static ErlangException Match(Term value) => new(T(A(ErlangErrorReasons.BadMatch), value));

    private static ErlangException Choice(Term value) => new(T(A(ErlangErrorReasons.CaseClause), value));

    private static ErlangException Clause() => new(ErlangErrorReasons.FunctionClause);

    private static Term Require(Term value) => value is TupleTerm { Items: [Atom { Name: K.Ok }, var item] }
        ? item : throw Match(value);

    private static (Term First, Term Second) Pair(Term value) => value is TupleTerm { Items: [var first, var second] }
        ? (first, second) : throw Match(value);

    private async ValueTask<Term> Catch(ValueTask<Term> pending)
    {
        try
        {
            return await pending;
        }
        catch (ErlangException failure)
        {
            return failure.ExceptionClass switch
            {
                ErlangExceptionClasses.Throw => failure.Reason,
                ErlangExceptionClasses.Exit => T(A(D.Exit), failure.Reason),
                _ => T(A(D.Exit), T(failure.Reason, context.CaptureSourceFailure(failure).StackTraceTerm))
            };
        }
    }

    private Term Get(string key) => context.Dictionary.TryGetValue(A(key), out var result) ? result : Undefined;

    private DiskLogEntry Current => DiskLogEntry.Read(Get(S.Log));

    private void Save(DiskLogEntry log) => context.Dictionary[A(S.Log)] = log.Encode();

    private void ClearFull() => context.Dictionary.Remove(A(S.IsFull));
}
