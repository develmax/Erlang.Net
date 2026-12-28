// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/disk_log_1.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using F = Erlang.LocalFileNames;
using K = Erlang.FileProtocol;
using D = Erlang.DiskLogStorageNames;
using H = Erlang.DiskLogLayout;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class DiskLogStorage(ProcessContext context)
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            foreach (var (function, arity, line) in D.Exports)
                target.RegisterReviewedManagedLibrary789(
                    D.Module,
                    function,
                    arity,
                    (caller, args) => new DiskLogStorage(caller).Invoke(function, line, args)
                );
        }));

    private async ValueTask<Term> Invoke(string function, int line, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(D.Module, function);

        ErlangException Clause() => FileSource.Error(
            context,
            function,
            args,
            A(ErlangErrorReasons.FunctionClause),
            line,
            module: D.Module,
            source: D.Source
        );

        if (function == D.IsQuiet) return Boolean(IsQuiet);
        Term first = args[0];
        switch (function)
        {
            case D.SetQuiet:
                return SetQuiet(first);
            case D.IsHead:
                return first is BitString { IsBinary: true } bytes ? HeaderKind(bytes) : throw Clause();
            case D.Logl:
                {
                    var (data, size) = await Format(first);

                    return T(data, Number(size));
                }
            case D.IntOpen:
            case D.ExtOpen:
                if (args[2] is not Atom { Name: D.ReadOnly or K.ReadWrite }) throw Clause();

                return await Open(
                    first,
                    args[1],
                    args[2],
                    args[3],
                    function == D.IntOpen
                );
            case D.Chunk:
            case D.ChunkReadOnly:
                return await Chunk(
                    first,
                    args[1],
                    args[2],
                    args[3],
                    args[4],
                    function == D.ChunkReadOnly
                );
            case D.Position:
            case D.Sync:
            case D.Truncate:
            case D.TruncateAt:
            case D.WriteCache:
            case D.Fwrite:
            case D.Fclose:
            case D.Close:
                if (function == D.Fwrite && args[3].Equals(I(0))) return Success(first);
                if (!DiskLogBuffer.IsBuffer(first)) throw Clause();

                return await FileOperation(function, DiskLogBuffer.Read(first), args);
            case D.ReadSizeFile:
            case D.ReadSizeFileVersion:
                {
                    var version = await ReadSize(first);

                    return function == D.ReadSizeFile ? version.Items[0] : version;
                }
            case D.ReadIndexFile:
                {
                    var (current, items, other, count) = await ReadIndex(first);

                    return T(
                        Number(current),
                        Number(items),
                        Number(other),
                        Number(count)
                    );
                }
            case D.PrintIndexFile:
                return await PrintIndex(first);
            case D.RemoveFiles:
                return await Remove(
                    first,
                    args[1],
                    Value(args[2]),
                    Value(args[3])
                );
            case D.MfIntOpen:
            case D.MfExtOpen:
                return await OpenWrap(args, function == D.MfIntOpen);
            case D.OpenRotateLogFile:
                return await OpenRotation(first, args[1], args[2]);
            case D.RotateFiles:
                return await RotateFiles(first, Value(args[1]));
            case D.MfSync when DiskLogRotation.IsRotation(first):
            case D.DoRotate:
            case D.RotateExtLog:
            case D.RotateWriteCache:
            case D.RotateExtClose:
            case D.ChangeSizeRotate:
            case D.GetRotateSize:
                if (!DiskLogRotation.IsRotation(first)) throw Clause();

                return await RotationOperation(function, DiskLogRotation.Read(first), args);
            default:
                if (!DiskLogWrap.IsWrap(first)) throw Clause();

                return await WrapOperation(function, DiskLogWrap.Read(first), args);
        }
    }

    private ValueTask<Term> Call(string module, string function, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            module,
            function,
            args
        );

    private ValueTask<Term> File(string function, params Term[] args) => Call(FileModule.Name, function, args);

    private ValueTask<Term> Runtime(string function, params Term[] args) => Call(K.Erlang, function, args);

    private static TupleTerm T(params Term[] items) => Term.Tuple(items);

    private static Term Empty => Nil.Value;

    private static Atom Ok => A(K.Ok);

    private static TupleTerm Success(Term item) => T(Ok, item);

    private static TupleTerm Error(Term item) => T(A(K.Error), item);

    private static TupleTerm Failure(string reason, Term file) => Error(T(A(reason), file));

    private static bool IsOk(Term term) => term is Atom { Name: K.Ok };

    private static bool IsError(Term term) => term is TupleTerm { Items: [Atom { Name: K.Error }, _] };

    private static Atom Boolean(bool value) => A(value ? K.True : D.False);

    private static Integer Number(BigInteger value) => new(value);

    private static BigInteger Value(Term value) => value is Integer n
        ? n.Value
        : throw new ErlangException(ErlangErrorReasons.BadArithmetic);

    private static ErlangException Throw(Term reason) => new(reason, ErlangExceptionClasses.Throw);

    private static ErlangException Exit(string reason, Term result) => new(T(A(reason), result), ErlangExceptionClasses.Exit);

    private static ErlangException Choice(Term reason) => new(T(A(ErlangErrorReasons.CaseClause), reason));

    private static ErlangException Match(Term result) => new(T(A(ErlangErrorReasons.BadMatch), result));

    private static Term Matched(Term value) => value is TupleTerm { Items: [Atom { Name: K.Ok }, var result] }
        ? result : throw Match(value);

    private Term Caught(ErlangException failure) => failure.ExceptionClass switch
    {
        ErlangExceptionClasses.Throw => failure.Reason,
        ErlangExceptionClasses.Exit => T(A(D.Exit), failure.Reason),
        _ => T(A(D.Exit), T(failure.Reason, context.CaptureSourceFailure(failure).StackTraceTerm))
    };

    private bool IsQuiet => context.Dictionary.TryGetValue(A(D.Quiet), out Term? quiet) && quiet is Atom { Name: K.True };

    private Term SetQuiet(Term value)
    {
        var key = A(D.Quiet);
        Term before = context.Dictionary.TryGetValue(key, out Term? old) ? old : A(D.Undefined);
        context.Dictionary[key] = value;

        return before;
    }

    private async ValueTask Report(string format, Term name)
    {
        if (!IsQuiet) _ = await Call(
            ErrorLoggerLibraryNames.Module,
            D.InfoMessage,
            Term.String(format),
            Term.List(name)
        );
    }
}
