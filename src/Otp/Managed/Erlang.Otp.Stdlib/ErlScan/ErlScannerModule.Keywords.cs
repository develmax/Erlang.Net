// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/erl_scan.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using N = Erlang.ErlScannerNames;
using V = Erlang.ErlScannerVocabulary;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class ErlScannerModule
{
    internal static void RegisterKeywords(ModuleRegistry registry)
        => registry.InstallPreloaded(target =>
        {
            target.RegisterReviewedManagedLibrary789(
                N.Module,
                N.FixedReserved,
                1,
                (_, args) => ValueTask.FromResult<Term>(A(V.Contains(args[0]) ? V.True : V.False))
            );
            target.RegisterReviewedManagedLibrary789(
                N.Module,
                N.Reserved,
                1,
                (caller, args) => Reserved(caller, args[0])
            );
        });

    private static async ValueTask<Term> Reserved(ProcessContext caller, Term word)
    {
        using var entry = caller.EnterSourceTailCall(N.Module, N.Reserved);
        if (V.Contains(word))
            return A(V.True);
        Term extra;
        using (new CollectionFrame(
            N.Module,
            N.Reserved,
            1,
            2282
        ).Enter(caller))
            extra = await caller.Runtime.Modules.Call(
                caller,
                ErlFeatureNames.Module,
                ErlFeatureNames.Keywords,
                []
            );

        return await caller.Runtime.Modules.Call(
            caller,
            ListModuleNames.Module,
            V.Member,
            [word, extra]
        );
    }
}
