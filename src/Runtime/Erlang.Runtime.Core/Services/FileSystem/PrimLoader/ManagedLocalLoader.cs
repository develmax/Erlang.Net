// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/erl_prim_loader.erl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
using N = Erlang.LocalLoaderNames;
using F = Erlang.LocalFileNames;
using static Erlang.LocalLoaderLayout;

namespace Erlang;

internal sealed partial class ManagedLocalLoader(ProcessContext context)
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            foreach (var (name, arity) in N.Exports)
                target.RegisterReviewedManagedLibrary789(
                    N.Module,
                    name,
                    arity,
                    (caller, args) => new ManagedLocalLoader(caller).Invoke(name, args)
                );
        }));

    private LocalLoaderFunctions Closures => LocalLoaderFunctions.Register(context.Runtime);
    private static Term Yes => Term.A(N.True);
    private static Term No => Term.A(N.False);
    private static Term Undefined => Term.A(N.Undefined);
    private static Term Ok => Term.A(F.Ok);
    private static Term Error => Term.A(F.Error);

    private static Term Bool(bool value) => value ? Yes : No;

    private static Term Success(Term value) => Term.Tuple(Ok, value);

    private static Term Failure(string reason) => Term.Tuple(Error, Term.A(reason));

    private static Term Pair(Term a, Term b) => Term.Tuple(a, b);

    private static ErlangException Bad(Term value)
        => new(Pair(Term.A(ErlangErrorReasons.BadMatch), value));

    private static ErlangException Choice(Term value)
        => new(Pair(Term.A(ErlangErrorReasons.CaseClause), value));

    private static ErlangException BadRecord(Term value)
        => new(Pair(Term.A(N.BadState), value));

    private ValueTask<Term> InvokeModule(string module, string name, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            module,
            name,
            args
        );

    private ValueTask<Term> Bif(string name, params Term[] args)
        => InvokeModule(ErlangModuleNames.Module, name, args);

    private ValueTask<Term> File(string name, params Term[] args)
        => InvokeModule(F.Module, name, args);

    private ValueTask<Term> Zip(string name, params Term[] args)
        => InvokeModule(PrimZipNames.Module, name, args);

    private ValueTask<Term> Init(string name, params Term[] args)
        => InvokeModule(InitializationNames.Module, name, args);

    private ValueTask<Term> Apply(Term value, params Term[] args)
        => value is FunctionTerm function ? function.Invoke(context, args)
            : throw new ErlangException(Pair(Term.A(ErlangErrorReasons.BadFunction), value));

    private IDisposable Site(string function, int arity, int line)
        => context.EnterGeneratedFunction(
            N.Module,
            function,
            arity,
            Term.List(
                Pair(Term.A(ErlangSourceLocationNames.File), Term.String(LocalDirectoryLoaderNames.Source)),
                Pair(Term.A(ErlangSourceLocationNames.Line), Term.I(line))
            ),
            new object()
        );

    private ErlangException Clause(string name, int line, params Term[] args)
    {
        using var frame = Site(name, args.Length, line);

        return context.CaptureSourceFailure(new ErlangException(ErlangErrorReasons.FunctionClause), args);
    }

    private async ValueTask<Term> Invoke(string name, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(N.Module, name);
        context.Cancellation.ThrowIfCancellationRequested();
        switch (name)
        {
            case F.Start:
                return await Start();
            case N.GetPath:
                return await Request(Pair(Term.A(name), Nil.Value));
            case N.SetPath:
                if (args[0] is not (Cons or Nil)) throw Clause(name, 231, args[0]);

                return await Request(Pair(Term.A(name), args[0]));
            case N.Purge:
                return await Request(Term.A(name));
            case N.GetFile:
                Term path = args[0] is Atom atom ? Term.String(atom.Name) : args[0];

                return await CheckFile(name, path, await Request(Pair(Term.A(name), path)));
            case N.GetModules:
                return await Request(Pair(Term.A(name), Term.Tuple(args.ToArray())));
            case N.PrimaryRequest:
                if (!(args[0] is Atom { Name: N.Undefined } && args[1] is Atom { Name: N.Undefined }
                    && args[2] is Atom { Name: N.Undefined })
                    && !(args[0] is Nil or Cons && args[1] is BitString { IsBinary: true } && IsInfo(args[2])))
                    throw Clause(name, 369, args.ToArray());

                return await Request(Term.Tuple(
                    Term.A(name),
                    args[0],
                    args[1],
                    args[2],
                    args[3]
                ));
            case N.GetCwd:
                _ = await Configuration();

                return await CheckFile(name, args.Count == 0 ? Nil.Value : args[0], await File(name, args.ToArray()));
            case N.Basename:
                return Bool(await IsBasename(args[0]));
            case N.PrimInit:
                return await Initialize();
            case N.PrimGetCwd:
                if (args[1] is not (Nil or Cons { Tail: Nil })) throw Clause(name, 1232, args.ToArray());
                await Debug(args[0], Pair(Term.A(N.GetCwd), args[1]));

                return Pair(await File(N.GetCwd, Cons.Items(args[1]).ToArray()), args[0]);
            case N.PrimListDir:
                return Pair(await Primitive(args[0], N.ListDir, args[1]), args[0]);
            case N.PrimReadFile:
                return Pair(await Primitive(args[0], F.ReadFile, args[1]), args[0]);
            case N.PrimReadInfo:
                return Pair(await Primitive(
                    args[0],
                    N.ReadInfo,
                    args[1],
                    args[2]
                ), args[0]);
            default:
                {
                    using var site = Site(
                        name,
                        1,
                        name switch
                        {
                            N.ListDir => LocalDirectoryLoaderNames.Listing,
                            N.ReadInfo => LocalDirectoryLoaderNames.ReadFile,
                            N.LinkInfo => LocalDirectoryLoaderNames.ReadLink,
                            _ => 299
                        }
                    );

                    return await CheckFile(name, args[0], await Client(name, args[0]));
                }
        }
    }

    private async ValueTask<Term> Client(string operation, Term path)
    {
        var primary = await Configuration();
        using var site = Site(LocalDirectoryLoaderNames.Client, 2, LocalDirectoryLoaderNames.ClientName);
        var split = await SplitName(primary, path);
        if (split is TupleTerm { Items: [_, var local] }) return await File(operation, local);

        return await Request(Pair(Term.A(operation), split));
    }

    private static bool IsInfo(Term value)
        => value is TupleTerm { Items: [Atom { Name: PrimZipNames.FileInfo }, ..] } info && info.Items.Count == InfoFields;
}
