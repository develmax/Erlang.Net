// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/zip.erl and include/zip.hrl.
// Copyright Ericsson AB 2006-2026. See licenses/OTP-LICENSE.txt.
using F = Erlang.LocalFileNames;
using N = Erlang.ZipNames;
using Z = Erlang.ZlibNames;
using static Erlang.ZipLayout;

namespace Erlang;

internal sealed partial class ZipModule(ProcessContext context)
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            foreach (var (name, arity) in N.Exports)
                target.RegisterReviewedManagedLibrary789(
                    N.Module,
                    name,
                    arity,
                    (caller, args) => new ZipModule(caller).Invoke(name, args)
                );
        }));

    internal static void RegisterArchiveIo(ModuleRegistry registry)
        => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            foreach (var arity in new[] { 1, 2 })
                target.RegisterReviewedManagedLibrary789(
                    IoLibrary.Name,
                    N.Format,
                    arity,
                    (caller, args) => IoLibrary.Invoke(caller, N.Format, args)
                );
        }));

    private ZipFunctions Functions => ZipFunctions.Register(context.Runtime);

    private static Atom Ok => Term.A(F.Ok);

    private static Term Success(Term value) => Term.Tuple(Ok, value);

    private static Term Failure(Term reason) => Term.Tuple(Term.A(F.Error), reason);

    private static Term Boolean(bool value) => Term.A(value ? N.True : N.False);

    private static bool IsTrue(Term value) => value is Atom { Name: N.True };

    private static ErlangException Throw(Term value) => new(value, ErlangExceptionClasses.Throw);

    private static ErlangException Throw(string reason) => Throw(Term.A(reason));

    private static ErlangException Match(Term value) => new(Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), value));

    private static ErlangException Choice(Term value) => new(Term.Tuple(Term.A(ErlangErrorReasons.CaseClause), value));

    private static TupleTerm Pair(Term value) => value is TupleTerm { Items.Count: 2 } pair ? pair : throw Match(value);

    private static Term[] With(TupleTerm tuple, int index, Term value)
    {
        var items = tuple.Items.ToArray();
        items[index] = value;

        return items;
    }

    private static Term Location(int line, string source = N.Source) => Term.List(
        Term.Tuple(Term.A(N.File), Term.String(source)),
        Term.Tuple(Term.A(N.Line), Term.I(line))
    );

    private IDisposable Frame(string function, int arity, int line)
        => context.EnterGeneratedFunction(
            N.Module,
            function,
            arity,
            Location(line),
            new object()
        );

    private ErlangException Clause(string name, int line, params Term[] args)
        => RuntimeExceptionCapture.Call(
            context,
            new ErlangException(ErlangErrorReasons.FunctionClause),
            context.CaptureExecutionChain(),
            N.Module,
            name,
            args,
            false,
            Location(line)
        );

    private ErlangException Error(
        string function,
        int arity,
        int line,
        Term reason
    )
    {
        using var frame = Frame(function, arity, line);

        return context.CaptureSourceFailure(new ErlangException(reason));
    }

    private ValueTask<Term> Call(string module, string function, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            module,
            function,
            args
        );

    private ValueTask<Term> Bif(string name, params Term[] args) => Call(ErlangModuleNames.Module, name, args);

    private ValueTask<Term> Lists(string name, params Term[] args) => Call(ListModuleNames.Module, name, args);

    private ValueTask<Term> Filename(string name, params Term[] args) => Call(FilenameLibraryNames.Module, name, args);

    private ValueTask<Term> Apply(Term function, params Term[] args)
        => function is FunctionTerm code ? code.Invoke(context, args)
            : throw new ErlangException(Term.Tuple(Term.A(ErlangErrorReasons.BadFunction), function));

    private async ValueTask<Term> Invoke(string name, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(N.Module, name);
        context.Cancellation.ThrowIfCancellationRequested();
        var arg = args[0];
        var options = args.Count == 1 ? Nil.Value : args[^1];
        switch (name)
        {
            case N.Open:
                return await Open(arg, options);
            case N.Get or N.GetCrc or N.Close or N.Directory:
                return await SendRequest(name, args);
            case N.Fold:
                return await Fold(arg, args[1], args[2]);
            case N.Short or N.Long when arg is Pid server:
                return await PrintState(await Request(server, Term.A(N.StateRequest)), name == N.Long);
            case N.Short or N.Long:
                return await Catch(
                    N.Short,
                    2,
                    868,
                    () => Print(arg, name == N.Long)
                );
            case N.Module or N.Create:
                return await Catch(
                    N.Module,
                    3,
                    650,
                    () => WriteArchive(arg, args[1], args.Count == 3 ? args[2] : Nil.Value)
                );
            case N.Unzip or N.Extract:
                return await Catch(
                    N.Unzip,
                    2,
                    413,
                    () => Extract(arg, options)
                );
            default:
                return await Catch(
                    N.List,
                    2,
                    721,
                    () => ListDirectory(arg, options)
                );
        }
    }

    // zip.erl uses catch and preserves throws, exits and the actual error frames.
    private async ValueTask<Term> Catch(
        string function,
        int arity,
        int line,
        Func<ValueTask<Term>> operation
    )
    {
        using var frame = Frame(function, arity, line);
        Term result;
        try
        {
            result = await operation();
        }
        catch (ErlangException failure)
        {
            result = failure.ExceptionClass switch
            {
                ErlangExceptionClasses.Throw => failure.Reason,
                ErlangExceptionClasses.Exit => Term.Tuple(Term.A(N.Exit), failure.Reason),
                _ => Term.Tuple(Term.A(N.Exit), Term.Tuple(failure.Reason, context.CaptureSourceFailure(failure).StackTraceTerm))
            };
        }
        if (function == N.Short)
            return result is Atom { Name: F.Ok } ? result : Failure(result);

        return result is TupleTerm { Items: [Atom { Name: F.Ok }, _] } ? result : Failure(result);
    }

    private async ValueTask<Term> DeviceOpen(bool memory, Term source, Term options)
    {
        try
        {
            return await Device(memory, Term.Tuple(Term.A(F.Open), source, options), Nil.Value);
        }
        catch (ErlangException failure) when (failure.ExceptionClass == ErlangExceptionClasses.Throw
            && failure.Reason is TupleTerm { Items: [_, TupleTerm { Items: [_, var error] }] })
        {
            throw Throw(error);
        }
    }
}
