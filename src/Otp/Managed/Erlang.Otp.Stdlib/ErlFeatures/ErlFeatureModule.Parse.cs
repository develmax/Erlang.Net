// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/erl_features.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using F = Erlang.ErlFeatureNames;
using N = Erlang.ErlFeatureTerms;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class ErlFeatureModule
{
    private async ValueTask<Term> Parse(Term options, Term fallback)
    {
        var predicate = DirectOtpClosure.Create(
            context,
            F.Module,
            N.SelectOperation,
            N.Identity,
            [],
            static (_, args) => ValueTask.FromResult<Term>(A(args[0] is TupleTerm
            {
                Items: [Atom { Name: N.Feature }, _, Atom { Name: N.Enable or N.Disable }]
            } ? N.True : N.False)),
            N.OperationIndex
        );
        Term operations;
        using (Frame(F.InitializeParse, 2, 270))
            operations = await Call(
                ListModuleNames.Module,
                N.Filter,
                predicate,
                options
            );
        var state = new Configuration(Cons.Items(await Active(N.EnabledFeatures)));
        var choices = Cons.Items(await Configurable()).ToArray();
        foreach (var operation in Cons.Items(operations))
        {
            await context.ReduceAsync();
            var items = ((TupleTerm)operation).Items;
            state.Apply(items[1], items[2] is Atom { Name: N.Enable }, choices);
        }
        var invalid = ValidateOptions(state.Requested, choices, Cons.Items(await All()).ToArray());
        if (invalid is not null)
            return invalid;
        Term callback = fallback;
        foreach (var enabled in state.Added)
            callback = await Wrap(enabled, callback, true);
        foreach (var disabled in state.Removed)
            callback = await Wrap(disabled, callback, false);
        var active = await Call(
            ErlangModuleNames.Module,
            N.Subtract,
            Cons.From(state.Added),
            Cons.From(state.Removed)
        );

        return Tuple(A(N.Ok), Tuple(active, callback));
    }

    private async ValueTask<Term> Update(IReadOnlyList<Term> args)
    {
        var feature = args[1];
        if (!Cons.Items(await Configurable()).Contains(feature))
        {
            var reason = Cons.Items(await All()).Contains(feature) ? N.NotConfigurable : N.InvalidFeatures;

            return Failure(reason, [feature]);
        }
        var active = args[2];
        bool enable;
        switch (args[0])
        {
            case Atom { Name: N.Enable }:
                enable = true;
                Term present;
                using (Frame(F.UpdateParse, 4, 293))
                    present = await Call(
                        ListModuleNames.Module,
                        N.Member,
                        feature,
                        active
                    );
                if (present is Atom { Name: N.False })
                    active = new Cons(feature, active);
                break;
            case Atom { Name: N.Disable }:
                enable = false;
                using (Frame(F.UpdateParse, 4, 300))
                    active = await Call(
                        ErlangModuleNames.Module,
                        N.Subtract,
                        active,
                        List(feature)
                    );
                break;
            default:
                throw new CollectionFrame(
                    F.Module,
                    F.UpdateParse,
                    4,
                    291
                ).Case(context, args[0]);
        }
        var callback = await Wrap(feature, args[3], enable);

        return Tuple(A(N.Ok), Tuple(active, callback));
    }

    private async ValueTask<FunctionTerm> Wrap(Term feature, Term fallback, bool enable)
    {
        var words = await Keywords(feature);

        return DirectOtpClosure.Create(
            context,
            F.Module,
            enable ? N.EnableClosure : N.DisableClosure,
            N.Identity,
            [fallback, words],
            enable ? Include : Exclude,
            enable ? N.EnableIndex : N.DisableIndex
        );
    }

    private static ValueTask<Term> Include(ProcessContext caller, IReadOnlyList<Term> args)
        => CheckWord(caller, args, true);

    private static ValueTask<Term> Exclude(ProcessContext caller, IReadOnlyList<Term> args)
        => CheckWord(caller, args, false);

    private static async ValueTask<Term> CheckWord(
        ProcessContext caller,
        IReadOnlyList<Term> args,
        bool enable
    )
    {
        if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
            await caller.YieldExecution();
        var present = await caller.Runtime.Modules.Call(
            caller,
            ListModuleNames.Module,
            N.Member,
            [args[0], args[2]]
        );
        if (present is Atom { Name: N.True })
            return A(enable ? N.True : N.False);
        if (args[1] is FunctionTerm { Arity: 1 } callback)
            return await caller.InvokeLibraryCallback(callback, [args[0]]);

        return await new CollectionFrame(
            F.Module,
            enable ? N.EnableClosure : N.DisableClosure,
            3,
            enable ? 316 : 324
        ).Invoke(caller, args[1], [args[0]]);
    }
}
