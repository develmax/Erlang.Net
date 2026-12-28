// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/erl_features.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using F = Erlang.ErlFeatureNames;
using N = Erlang.ErlFeatureTerms;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class ErlFeatureModule
{
    // Only the explicit inspection profile can request BEAM metadata. It
    // delegates file and module access to the two selected guest providers.
    private async ValueTask<Term> Used(Term module)
    {
        using var entry = context.EnterSourceTailCall(F.Module, F.Used);
        Term source;
        if (module is Atom)
        {
            Term result;
            using (Frame(F.Used, 1, 515))
                result = await Call(InterpreterCodeNativeNames.Module, N.ObjectCode, module);
            if (result is Atom { Name: N.Error })
                return A(N.Missing);
            if (result is not TupleTerm { Items: [_, var binary, _] })
                throw new CollectionFrame(
                    F.Module,
                    F.Used,
                    1,
                    515
                ).Case(context, result);
            source = binary;
        }
        else if (module is Cons or Nil)
            source = module;
        else
            throw new CollectionFrame(
                F.Module,
                F.Used,
                1,
                514
            ).Clause(context, [module]);

        Term chunks;
        using (Frame(N.FeaturesIn, 1, 525))
            chunks = await Call(
                F.BeamLibrary,
                N.Chunks,
                source,
                List(Term.String(N.Metadata)),
                List(A(N.AllowMissing))
            );
        if (chunks is not TupleTerm
            {
                Items: [Atom { Name: N.Ok }, TupleTerm
                {
                    Items: [_, Cons { Head: TupleTerm { Items: [_, var meta] }, Tail: Nil }]
                }]
            })
            return A(N.Missing);
        if (meta is Atom { Name: N.MissingChunk })
            return Nil.Value;
        Term properties;
        using (Frame(N.FeaturesIn, 1, 529))
            properties = await Call(ErlangModuleNames.Module, N.Decode, meta);

        return await Call(
            ProplistModuleNames.Module,
            ProplistModuleNames.GetValue,
            A(N.EnabledFeatures),
            properties,
            Nil.Value
        );
    }
}
