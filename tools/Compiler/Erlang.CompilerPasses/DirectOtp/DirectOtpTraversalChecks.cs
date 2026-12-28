using Erlang.Compiler.Passes;
using N = DirectOtpNames;
using D = DirectOtpDiagnostics;
using F = DirectOtpFixtures;
using T = DirectOtpTraversalFixtures;
using C = DirectOtpControlFixtures;
using S = DirectOtpServiceFixtures;
using R = DirectOtpServerFixtures;
using M = DirectOtpManagerFixtures;
using L = DirectOtpLibraryFixtures;
using K = DirectOtpCompilerFixtures;
using B = DirectOtpDataFixtures;
using X = DirectOtpMarkupFixtures;
using P = Erlang.Compiler.Passes.PassPrimitives;

internal static class DirectOtpTraversalChecks
{
    internal static int Run(string root, DirectOtpPlan plan, DirectOtpProfile profile)
    {
        var fixture = plan.Modules.First() with { Module = F.Module, Exports = [F.Export], StackFile = F.Module + N.ErlangExtension, ExpandedLookup = null };
        string identity = profile is DirectOtpProfile.Library or DirectOtpProfile.Compiler or DirectOtpProfile.Data
            ? plan.Modules.First(module => module.CallbackFingerprint is not null).CallbackFingerprint!
            : plan.Modules.Single(module => module.CallbackFingerprint is not null).CallbackFingerprint!;

        DirectOtpSource? bifs = null;

        void Check(
            string source,
            string[] imports,
            bool callback,
            bool reject,
            DirectOtpPlan.Callback[]? sites = null,
            string[]? folded = null,
            bool lookup = false,
            bool evaluate = false,
            bool callTypes = false,
            string? fixtureModule = null
        )
        {
            string module = fixtureModule ?? (callTypes ? DirectOtpCallTypeNames.Module : evaluate ? DirectOtpSsaNames.Module : F.Module);
            string header = fixtureModule is not null ? F.Header(module)
                : callTypes ? DirectOtpCallTypeFixtures.Header : evaluate ? DirectOtpSsaFixtures.Header : F.Source;
            var parsed = BeamPassCompiler.AnalyzeSource(
                Path.Combine(root, module + N.ErlangExtension),
                header + (lookup ? DirectOtpTypeFixtures.LookupExport : string.Empty) + source + "\n",
                (_, _, _) => null
            );
            if (parsed.Lint is not object[] { Length: 2 } lint || lint[0] is not N.Success)
                throw new InvalidDataException(D.Lint + source);
            var input = new DirectOtpSource(
                fixture with
                {
                    Imports = imports,
                    CallbackFingerprint = callback ? identity : null,
                    Callbacks = sites,
                    Folded = folded,
                    Module = module,
                    StackFile = module + N.ErlangExtension,
                    Exports = evaluate ? [DirectOtpSsaFixtures.Entry]
                        : lookup ? [DirectOtpTypeFixtures.LookupMfa, F.Export] : fixture.Exports,
                    ExpandedLookup = lookup ? DirectOtpTypeFixtures.LookupMfa : null
                },
                profile
            );
            object forms = Pass_erl_internal.Run_add_predefined_functions_1(parsed.Forms);
            forms = BeamPassCompiler.OnWorkerAsync(() => Pass_erl_expand_records.Run_module_2(forms, P.Empty)).GetAwaiter().GetResult();
            try
            {
                input.ReadForms(forms);
                var emitter = new DirectOtpEmitter();
                if (evaluate)
                    emitter.Emit(bifs!);
                emitter.Emit(input);
                emitter.EmitShared();
            }
            catch (InvalidDataException) when (reject)
            {
                return;
            }
            if (reject)
                throw new InvalidOperationException(D.Rejected + source);
        }

        if (profile == DirectOtpProfile.Data)
        {
            foreach (var row in B.Accept)
                Check(
                    row.Source,
                    row.Imports,
                    row.Sites is not null,
                    false,
                    row.Sites
                );
            foreach (var row in B.Reject)
                Check(
                    row.Source,
                    row.Imports,
                    row.Sites is not null,
                    true,
                    row.Sites
                );
            foreach (var row in X.Accept.Concat(DirectOtpRangeFixtures.Accept))
                Check(
                    row.Source,
                    row.Imports,
                    false,
                    false
                );
            foreach (var row in X.Reject.Concat(DirectOtpRangeFixtures.Reject))
                Check(
                    row.Source,
                    row.Imports,
                    false,
                    true
                );
            foreach (var row in DirectOtpXmlFixtures.Accept)
                Check(
                    row.Source,
                    row.Imports,
                    false,
                    false,
                    fixtureModule: row.Module
                );
            foreach (var row in DirectOtpXmlFixtures.Reject)
                Check(
                    row.Source,
                    row.Imports,
                    false,
                    true,
                    fixtureModule: row.Module
                );
            Console.WriteLine(B.Reject.Length + X.Reject.Length + DirectOtpRangeFixtures.Reject.Length + DirectOtpXmlFixtures.Reject.Length);

            return 0;
        }

        if (profile == DirectOtpProfile.Compiler)
        {
            foreach (var row in K.Accept)
                Check(
                    row.Source,
                    row.Imports,
                    row.Sites is not null,
                    false,
                    row.Sites
                );
            foreach (var row in K.Reject)
                Check(
                    row.Source,
                    row.Imports,
                    row.Sites is not null,
                    true,
                    row.Sites
                );
            foreach (var row in DirectOtpTypeFixtures.Accept)
                Check(
                    row.Source,
                    row.Imports,
                    false,
                    false
                );
            foreach (var row in DirectOtpTypeFixtures.Reject)
                Check(
                    row.Source,
                    row.Imports,
                    false,
                    true
                );
            Check(
                DirectOtpTypeFixtures.Lookup,
                [],
                false,
                false,
                lookup: true
            );
            foreach (string source in DirectOtpTypeFixtures.RejectLookup)
                Check(
                    source,
                    [],
                    false,
                    true,
                    lookup: true
                );
            foreach (var row in DirectOtpAssemblerFixtures.Accept)
                Check(
                    row.Source,
                    row.Imports,
                    false,
                    false
                );
            foreach (var row in DirectOtpAssemblerFixtures.Reject)
                Check(
                    row.Source,
                    row.Imports,
                    false,
                    true
                );
            foreach (var row in DirectOtpSharingFixtures.Accept)
                Check(
                    row.Source,
                    row.Imports,
                    false,
                    false
                );
            foreach (var row in DirectOtpSharingFixtures.Reject)
                Check(
                    row.Source,
                    row.Imports,
                    false,
                    true
                );
            var primitives = DirectOtpPlan.Load(root, DirectOtpProfile.Standalone).Modules.Single(item => item.Module == DirectOtpSsaNames.Bifs);
            bifs = new DirectOtpSource(primitives, DirectOtpProfile.Standalone);
            bifs.Read(root);
            foreach (var row in DirectOtpSsaFixtures.Accept)
                Check(
                    row.Source,
                    row.Imports,
                    false,
                    false,
                    evaluate: row.Evaluate
                );
            foreach (var row in DirectOtpSsaFixtures.Reject)
                Check(
                    row.Source,
                    row.Imports,
                    false,
                    true,
                    evaluate: row.Evaluate
                );
            foreach (var row in DirectOtpCallTypeFixtures.Accept)
                Check(
                    row.Source,
                    row.Imports,
                    false,
                    false,
                    callTypes: true
                );
            foreach (var row in DirectOtpCallTypeFixtures.Reject)
                Check(
                    row.Source,
                    row.Imports,
                    false,
                    true,
                    callTypes: true
                );
            foreach (var row in DirectOtpUtilityFixtures.Accept)
                Check(
                    row.Source,
                    row.Imports,
                    false,
                    false,
                    fixtureModule: row.Module
                );
            foreach (var row in DirectOtpUtilityFixtures.Reject)
                Check(
                    row.Source,
                    row.Imports,
                    false,
                    true,
                    fixtureModule: row.Module
                );
            Console.WriteLine(K.Reject.Length + DirectOtpTypeFixtures.Reject.Length
                + DirectOtpTypeFixtures.RejectLookup.Length + DirectOtpAssemblerFixtures.Reject.Length
                + DirectOtpSharingFixtures.Reject.Length + DirectOtpSsaFixtures.Reject.Length
                + DirectOtpCallTypeFixtures.Reject.Length + DirectOtpUtilityFixtures.Reject.Length);

            return 0;
        }

        if (profile == DirectOtpProfile.Library)
        {
            foreach (var row in L.Accept)
                Check(
                    row.Source,
                    row.Imports,
                    row.Sites is not null,
                    false,
                    row.Sites
                );
            foreach (var row in L.Reject)
                Check(
                    row.Source,
                    row.Imports,
                    row.Sites is not null,
                    true,
                    row.Sites
                );
            Check(
                L.Forward,
                [],
                false,
                false,
                folded: L.Folded
            );
            foreach (var folded in L.RejectFolded)
                Check(
                    L.Forward,
                    [],
                    false,
                    true,
                    folded: folded
                );
            Console.WriteLine(L.Reject.Length + L.RejectFolded.Length);

            return 0;
        }

        if (profile == DirectOtpProfile.Manager)
        {
            foreach (var row in M.Accept)
                Check(
                    row.Source,
                    row.Imports,
                    row.Fingerprint,
                    false
                );
            foreach (var row in M.Reject)
                Check(
                    row.Source,
                    row.Imports,
                    row.Fingerprint,
                    true
                );
            Console.WriteLine(M.Reject.Length);

            return 0;
        }

        if (profile is DirectOtpProfile.Control or DirectOtpProfile.Service or DirectOtpProfile.Server)
        {
            var (accept, reject) = profile switch
            {
                DirectOtpProfile.Control => (C.Accept, C.Reject),
                DirectOtpProfile.Service => (S.Accept, S.Reject),
                _ => (R.Accept, R.Reject)
            };
            foreach (var row in accept)
                Check(
                    row.Source,
                    row.Imports,
                    false,
                    false
                );
            foreach (var row in reject)
                Check(
                    row.Source,
                    row.Imports,
                    false,
                    true
                );
            Console.WriteLine(reject.Length);

            return 0;
        }

        Check(
            T.Fold,
            [T.Reverse],
            false,
            false
        );
        Check(
            T.Collect,
            [DirectOtpTraversalNames.ErrorCall],
            false,
            false
        );
        Check(
            T.Callback,
            [T.Map],
            true,
            false
        );
        foreach (var test in T.Reject)
            Check(
                test.Source,
                test.Imports,
                test.Fingerprint,
                true
            );
        Console.WriteLine(T.Reject.Length);

        return 0;
    }
}
