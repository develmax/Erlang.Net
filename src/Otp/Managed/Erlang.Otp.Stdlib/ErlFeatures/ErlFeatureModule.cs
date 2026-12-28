// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/erl_features.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using F = Erlang.ErlFeatureNames;
using N = Erlang.ErlFeatureTerms;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class ErlFeatureModule(ProcessContext context)
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(target =>
        {
            void Add(string name, int arity)
                => target.RegisterReviewedManagedLibrary789(
                    F.Module,
                    name,
                    arity,
                    (caller, arguments) => new ErlFeatureModule(caller).Invoke(name, arguments)
                );

            Add(F.All, 0);
            Add(F.Configurable, 0);
            Add(F.Info, 1);
            Add(F.Short, 1);
            Add(F.Long, 1);
            Add(F.Enabled, 0);
            Add(F.Keywords, 0);
            Add(F.Keywords, 1);
            Add(F.InitializeParse, 2);
            Add(F.UpdateParse, 4);
            Add(F.KeywordFunction, 2);
            Add(F.KeywordFunction, 4);
            Add(F.FormatError, 1);
            Add(F.FormatError, 2);
        });

    internal static void RegisterInspection(ModuleRegistry registry)
        => registry.InstallPreloaded(target => target.RegisterReviewedManagedLibrary789(
            F.Module,
            F.Used,
            1,
            (caller, arguments) => new ErlFeatureModule(caller).Used(arguments[0])
        ));

    private async ValueTask<Term> Invoke(string name, IReadOnlyList<Term> args)
    {
        using var entry = context.EnterSourceTailCall(F.Module, name);

        return await Dispatch(name, args);
    }

    private ValueTask<Term> Dispatch(string name, IReadOnlyList<Term> args) => name switch
    {
        F.All => All(),
        F.Configurable => Configurable(),
        F.Info => Info(args[0]),
        F.Short => Short(args[0]),
        F.Long => Long(args[0]),
        F.Enabled => Active(N.EnabledFeatures),
        F.Keywords when args.Count == 0 => Active(F.Keywords),
        F.Keywords => Keywords(args[0]),
        F.InitializeParse or F.KeywordFunction when args.Count == 2 => Parse(args[0], args[1]),
        F.UpdateParse or F.KeywordFunction => Update(args),
        F.FormatError when args.Count == 1 => Message(args[0]),
        F.FormatError => Describe(args[0], args[1]),
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };

    private ValueTask<Term> Call(string module, string function, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            module,
            function,
            arguments
        );

    private IDisposable Frame(string function, int arity, int line)
        => new CollectionFrame(
            F.Module,
            function,
            arity,
            line
        ).Enter(context);

    private ValueTask<Term> Store(string key, Term value)
        => Call(
            PersistentTermNativeNames.Module,
            N.Put,
            Tuple(A(F.Module), A(key)),
            value
        );

    private ValueTask<Term> Load(string key, Term? fallback = null)
    {
        var item = Tuple(A(F.Module), A(key));

        return fallback is null
            ? Call(PersistentTermNativeNames.Module, N.Get, item)
            : Call(
                PersistentTermNativeNames.Module,
                N.Get,
                item,
                fallback
            );
    }

    private async ValueTask<MapTerm> InitializeSpecs()
    {
        var tests = await Call(OsNativeNames.Module, OsNativeNames.GetEnv, Term.String(N.TestVariable));
        var specs = ErlFeatureDefinition.Build(tests.Equals(Term.String(N.TestEnabled)));
        await Store(N.FeatureSpecs, specs);

        return specs;
    }

    private async ValueTask<Term> All()
    {
        var map = await Load(N.FeatureSpecs, A(N.None));
        if (map is Atom { Name: N.None })
            map = await InitializeSpecs();
        Term keys;
        using (Frame(F.All, 0, 108))
            keys = await Call(MapModuleNames.Module, N.Keys, map);

        return await Call(ListModuleNames.Module, N.Sort, keys);
    }

    private async ValueTask<Term> Configurable(bool approvedOnly = false)
    {
        var names = new List<Term>();
        foreach (var feature in Cons.Items(await All()))
        {
            Term info = await Info(feature);
            var state = await Call(
                MapModuleNames.Module,
                N.Get,
                A(N.Status),
                info
            );
            if (state is Atom { Name: N.Approved } || !approvedOnly && state is Atom { Name: N.Experimental })
                names.Add(feature);
        }

        return Cons.From(names);
    }

    private async ValueTask<Term> Info(Term feature)
    {
        await Validate(feature, F.Info, 218);
        var specs = await Load(N.FeatureSpecs);

        using (Frame(F.Info, 1, 221))
            return await Call(
                MapModuleNames.Module,
                N.Get,
                feature,
                specs
            );
    }

    private async ValueTask<Term> Keywords(Term feature)
    {
        await Validate(feature, F.Keywords, 227);
        Term info;
        using (Frame(F.Keywords, 1, 229))
            info = await Info(feature);
        if (info is not MapTerm map || !map.TryGet(A(F.Keywords), out var words))
            throw new CollectionFrame(
                F.Module,
                F.Keywords,
                1,
                229
            ).Error(
                context,
                Tuple(A(ErlangErrorReasons.BadMatch), info)
            );

        return words!;
    }

    private async ValueTask Validate(Term feature, string function, int line)
    {
        if (Cons.Items(await All()).Contains(feature))
            return;
        var cause = new MapTerm(new Dictionary<Term, Term> { [I(1)] = Term.String(N.Unknown) });
        var metadata = new MapTerm(new Dictionary<Term, Term>
        {
            [A(N.InfoModule)] = A(F.Module),
            [A(N.Cause)] = cause
        });
        var location = List(
            Tuple(A(N.File), Term.String(N.Source)),
            Tuple(A(N.Line), I(line)),
            Tuple(A(N.ErrorInfo), metadata)
        );
        var frame = new ErlangExecutionFrame(
            F.Module,
            function,
            1,
            context.CaptureExecutionChain(),
            SourceLocation: location
        );

        throw RuntimeExceptionCapture.Source(
            context,
            new ErlangException(N.InvalidFeature),
            frame,
            [feature]
        );
    }
}
