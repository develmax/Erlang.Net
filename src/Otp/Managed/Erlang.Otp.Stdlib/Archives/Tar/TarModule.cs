// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/erl_tar.erl and erl_tar.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using F = Erlang.LocalFileNames;
using N = Erlang.TarNames;
using Z = Erlang.ZlibNames;
using static Erlang.TarLayout;

namespace Erlang;

internal sealed partial class TarModule(ProcessContext context)
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            foreach (var (name, arity) in N.Exports)
                target.RegisterReviewedManagedLibrary789(
                    N.Module,
                    name,
                    arity,
                    (caller, args) => new TarModule(caller).Invoke(name, args)
                );
        }));

    private TarFunctions Functions => TarFunctions.Register(context.Runtime);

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

        return name switch
        {
            N.Init => await Init(arg, args[1], args[2]),
            N.Open => await Open(arg, options),
            N.Close => await Close(arg),
            N.Create => await Create(
                arg,
                args[1],
                args.Count == 3 ? options : Nil.Value,
                args.Count
            ),
            N.Add => await Add(args),
            N.Extract => await Extract(arg, options),
            N.Table => await Table(arg, options),
            N.Short or N.Long => await Print(arg, name == N.Long),
            N.FormatError => await FormatError(arg),
            _ => throw new ErlangException(ErlangErrorReasons.UndefinedFunction)
        };
    }
}
