// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/prim_zip.erl and zip_internal.hrl.
// Copyright Ericsson AB 2008-2025. See licenses/OTP-LICENSE.txt.
using F = Erlang.LocalFileNames;
using N = Erlang.PrimZipNames;
using Z = Erlang.ZlibNames;
using static Erlang.PrimZipLayout;

namespace Erlang;

internal sealed partial class ManagedPrimZip(ProcessContext context)
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            foreach (var (name, arity) in N.Exports)
                target.RegisterReviewedManagedLibrary789(
                    N.Module,
                    name,
                    arity,
                    (caller, args) => new ManagedPrimZip(caller).Invoke(name, args)
                );
        }));

    private PrimZipFunctions Functions => PrimZipFunctions.Register(context.Runtime);

    private async ValueTask<Term> Invoke(string name, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(N.Module, name);
        context.Cancellation.ThrowIfCancellationRequested();
        if (name == N.Splitter) return await Split(args[0], args[1], args[2]);
        if (name == F.Close) return IsArchive(args[0]) ? await Close((TupleTerm)args[0]) : Invalid();
        var filter = args.Count == 1 ? Functions.Bind(N.Filter) : args[0] as FunctionTerm;
        if (filter is not { Arity: 2 }) return Invalid();
        try
        {
            if (name == F.Open)
                return await Open(filter, args.Count == 1 ? Term.A(N.Undefined) : args[1], args[^1]);
            if (!IsArchive(args[2])) return Invalid();

            return await Fold(filter, args[1], (TupleTerm)args[2]);
        }
        catch (ErlangException thrown) when (thrown.ExceptionClass == ErlangExceptionClasses.Throw)
        {
            if (thrown.Reason is TupleTerm { Items: [Atom { Name: N.FilterThrow }, var reason] })
                throw Throw(reason);

            return Term.Tuple(Term.A(F.Error), thrown.Reason);
        }
    }

    private static bool IsArchive(Term term)
        => term is TupleTerm { Items: [Atom { Name: N.Archive }, _, _, _, _] };

    private static TupleTerm Archive(
        Term files,
        Term stream,
        Term input,
        Term state
    )
        => Term.Tuple(
            Term.A(N.Archive),
            files,
            stream,
            input,
            state
        );

    private static TupleTerm Finish(TupleTerm original, Term files, Term acc)
        => Success(Archive(
            files,
            original.Items[StreamIndex],
            original.Items[Input],
            original.Items[State]
        ), acc);

    private static TupleTerm Success(Term archive, Term acc) => Term.Tuple(Term.A(F.Ok), archive, acc);

    private static Term Invalid() => Term.Tuple(Term.A(F.Error), Term.A(F.Invalid));

    private static ErlangException Throw(Term reason) => new(reason, ErlangExceptionClasses.Throw);

    private static ErlangException Match(Term result) => new(Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), result));

    private static ErlangException Choice(Term result) => new(Term.Tuple(Term.A(ErlangErrorReasons.CaseClause), result));

    private ValueTask<Term> Call(string module, string name, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            module,
            name,
            args
        );

    private ValueTask<Term> Bif(string name, params Term[] args) => Call(ErlangModuleNames.Module, name, args);

    private ValueTask<Term> Apply(Term function, params Term[] args)
        => function is FunctionTerm code ? code.Invoke(context, args)
            : throw new ErlangException(Term.Tuple(Term.A(ErlangErrorReasons.BadFunction), function));

    private async ValueTask<Term> Open(FunctionTerm filter, Term acc, Term source)
    {
        var input = source switch
        {
            TupleTerm { Items: [Cons or Nil, BitString { IsBinary: true }] } => Functions.Bind(N.Memory),
            Cons or Nil => Functions.Bind(N.Disk),
            _ => throw Throw(Term.A(F.Invalid))
        };
        var options = Term.List(Term.A(F.Read), Term.A(F.Binary), Term.A(N.Raw));
        Term state = await Apply(input, Term.Tuple(Term.A(F.Open), source, options), Nil.Value);
        Term stream = await Call(Z.Module, Z.Open);
        var archive = Archive(
            Nil.Value,
            stream,
            input,
            state
        );
        try
        {
            return await Directory(archive, filter, acc);
        }
        catch (ErlangException)
        {
            _ = await Close(archive);
            throw;
        }
    }

    private async ValueTask<Term> Close(TupleTerm archive)
    {
        _ = await Apply(archive.Items[Input], Term.A(F.Close), archive.Items[State]);

        return await Call(Z.Module, Z.Close, archive.Items[StreamIndex]);
    }

    internal async ValueTask<Term> Callback(string name, IReadOnlyList<Term> captured, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(N.Module, name);

        return name switch
        {
            N.Filter when args[0] is TupleTerm { Items.Count: 3 } =>
                Term.Tuple(Term.A(N.True), Term.A(N.True), args[1]),
            N.Include or N.IncludeNew => Include(
                args[0],
                captured[0],
                args[1],
                false
            ),
            N.Memory => await MemoryInput(args[0], args[1]),
            N.Disk => await FileInput(args[0], args[1]),
            N.Info => Metadata(captured[0], captured[1]),
            N.Payload => await Contents(
                captured[0],
                captured[1],
                captured[2],
                captured[3]
            ),
            _ => throw Clause(N.Filter, FilterLine, args.ToArray())
        };
    }

    private ErlangException Clause(string function, int line, params Term[] args)
    {
        Term location = Term.List(Term.Tuple(Term.A(N.File), Term.String(N.Source)), Term.Tuple(Term.A(N.Line), Term.I(line)));
        var frames = new List<Term> { Term.Tuple(
            Term.A(N.Module),
            Term.A(function),
            Cons.From(args),
            location
        ) };
        var caller = context.CaptureExecutionChain();
        object? previous = null;
        while (caller != null && frames.Count < context.Runtime.BacktraceDepth)
        {
            if (caller.ContinuationIdentity is not { } id || !ReferenceEquals(previous, id))
                frames.Add(Term.Tuple(
                    Term.A(caller.Module),
                    Term.A(caller.Function),
                    caller.HostHandlerArguments is { } actual ? Cons.From(actual) : Term.I(caller.Arity),
                    caller.HostHandlerArguments is null ? caller.SourceLocation ?? Nil.Value : Nil.Value
                ));
            previous = caller.ContinuationIdentity;
            caller = caller.Parent;
        }

        return new ErlangException(ErlangErrorReasons.FunctionClause) { StackTraceTerm = Cons.From(frames), ExplicitStackTrace = true };
    }
}
