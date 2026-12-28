// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/erl_features.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using F = Erlang.ErlFeatureNames;
using N = Erlang.ErlFeatureTerms;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class ErlFeatureModule
{
    private sealed class Configuration(IEnumerable<Term> initial)
    {
        internal readonly List<Term> Added = [.. initial];
        internal readonly List<Term> Removed = [];
        internal readonly List<Term> Requested = [];

        private static void Add(List<Term> values, Term feature)
        {
            if (!values.Contains(feature))
                values.Add(feature);
        }

        internal void Apply(Term feature, bool enable, IReadOnlyList<Term> configurable)
        {
            if (feature is Atom { Name: F.All })
            {
                if (enable)
                {
                    foreach (Term item in configurable)
                        Add(Added, item);
                    Removed.Clear();
                }
                else
                {
                    Added.Clear();
                    foreach (Term item in configurable)
                        Removed.Remove(item);
                }

                return;
            }
            Requested.Add(feature);
            if (enable)
            {
                Add(Added, feature);
                Removed.Remove(feature);
            }
            else
            {
                Added.Remove(feature);
                Add(Removed, feature);
            }
        }
    }

    private async ValueTask<Term> Active(string key)
    {
        switch (await Load(N.InitDone, A(N.False)))
        {
            case Atom { Name: N.True }:
                break;
            case Atom { Name: N.False }:
                await Initialize();
                break;
            case var other:
                throw new CollectionFrame(
                    F.Module,
                    N.EnsureInit,
                    0,
                    475
                ).Case(context, other);
        }

        return await Load(key);
    }

    private async ValueTask Initialize()
    {
        var specs = await InitializeSpecs();
        await Store(N.EnabledFeatures, Nil.Value);
        await Store(F.Keywords, Nil.Value);
        var arguments = await Call(InitializationNames.Module, InitializationNames.GetArguments);
        var choices = Cons.Items(await Configurable()).ToArray();
        var state = new Configuration(Cons.Items(await Configurable(approvedOnly: true)));
        foreach (var flag in Cons.Items(arguments))
        {
            if (flag is not TupleTerm { Items: [Atom { Name: N.EnableFlag or N.DisableFlag } tag, var names] })
                continue;
            foreach (var item in Cons.Items(names))
            {
                Term name;
                try
                {
                    name = await Call(ErlangModuleNames.Module, N.ListToAtom, item);
                }
                catch (ErlangException)
                {
                    // An invalid or overlong flag is ignored by init_features/0.
                    continue;
                }
                if (name is Atom { Name: F.All } || choices.Contains(name))
                    state.Apply(name, tag.Name == N.EnableFlag, choices);
            }
        }
        Term enabled = Nil.Value;
        Term keywords = Nil.Value;
        foreach (var feature in state.Added)
        {
            if (Cons.Items(enabled).Contains(feature))
                continue;
            var info = (MapTerm)specs.Get(feature);
            enabled = new Cons(feature, enabled);
            keywords = Cons.From(Cons.Items(info.Get(A(F.Keywords))), keywords);
        }
        await Store(N.EnabledFeatures, enabled);
        await Store(F.Keywords, keywords);
        await Store(N.InitDone, A(N.True));
    }

    private static Term Failure(string reason, IEnumerable<Term> features)
        => Tuple(A(N.Error), Tuple(A(F.Module), Tuple(A(reason), Cons.From(features))));

    private static Term? ValidateOptions(
        IReadOnlyList<Term> requested,
        IReadOnlyList<Term> choices,
        IReadOnlyList<Term> known
    )
    {
        var invalid = requested.Where(item => !known.Contains(item)).ToArray();
        var fixedFeatures = requested.Where(item => known.Contains(item) && !choices.Contains(item)).ToArray();
        if (invalid.Length == 0)
            return fixedFeatures.Length == 0 ? null : Failure(N.NotConfigurable, fixedFeatures);

        return fixedFeatures.Length == 0
            ? Failure(N.InvalidFeatures, invalid)
            : Failure(N.IncorrectFeatures, invalid.Concat(fixedFeatures));
    }
}
