using Erlang;
using Erlang.Compiler;

namespace Erlang.Tests;

internal static class BeamCompiledProofChecks
{
    internal const string TestName = "compiler/beam/propagates-closed-list-and-closure-types";
    private const string WrongGuard = "An unconstrained or floating head must retain the numeric comparison.";
    private const string Classifier = """
        -module(classify_pipeline).
        -export([run/1]).
        run(A) when is_atom(A) -> classify(atom_to_list(A)).
        classify([C|_]) when C >= 65, C =< 90; C >= 192, C =< 222, C /= 215 -> true;
        classify(_) -> false.
        """;

    private const string Closures = """
        -module(closure_pipeline).
        -export([apply_all/2,dispatch/1,captured/2]).
        dispatch(X) ->
            ?MODULE:apply_all(X, [fun(V) -> {one,V} end,
                                  fun(V) -> {two,V} end,
                                  fun(V) -> {three,V} end,
                                  fun(V) -> {four,V} end,
                                  fun(V) -> {five,V} end]).
        captured(X,Y) -> ?MODULE:apply_all(X, [fun(V) -> {V,Y} end]).
        apply_all(X,Fs) -> [F(X) || F <- Fs].
        """;

    internal static async Task Run()
    {
        // A private function reached solely from atom_to_list/1 knows that C
        // is an integer code point. Only that version can use >= 91 and =/=.
        BeamModule closed = Classify(
            Classifier,
            "71A5BF476D2C1B3D2053304ADB478FD143AA4BA12B091E4636493C19697B7907",
            "8AF62431ECAE3CB21A8FED61EE6C35AF0A69755137DF04C5985B23252E7C60C1"
        );
        BeamModule exposed = Classify(
            Classifier.Replace("run/1", "run/1,classify/1", StringComparison.Ordinal),
            "ECCD00E47EC73D61EA9CC6EB8DADE1778C42CB7B621D5C946A0502E40DEBAD66",
            "F1D5F04FE44343CF90F5215EBB991D0643C80917E3898D792E43E001CAEFC1CD"
        );
        BeamModule mixed = Classify(
            Classifier.Replace("run/1", "run/1,other/1", StringComparison.Ordinal)
                .Replace("run(A)", "other(N) when is_float(N) -> classify([N]).\nrun(A)", StringComparison.Ordinal),
            "BFEA01C9933D2D897D6A6E088AA37F5A9B3C5905698AE2E90E2FD4D74DE55860",
            "6A78B62778DA328374D0A21596C8B4696C189605C5E234389261E9313FF85064"
        );

        // Five closed environments fit in X registers before a single tail
        // call. The second function also verifies a non-empty environment.
        _ = BeamCompiledPassChecks.Compile(
            "closure_pipeline",
            Closures,
            [],
            "7E9C67360402B7910DE65C30F9555657DDC33D7050EA604857701D01FEE9484F",
            "0CD2EE406D48C5A938ECE70A3857741B38C3CFAF95C0CF4FF5FF586989C9AE34"
        );

        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term yes = Term.A("true");
            Term no = Term.A("false");
            var excluded = new FloatTerm(215.0);
            if (!no.Equals(await exposed.Invoke(context, "classify", Term.List(excluded)))
                || !no.Equals(await mixed.Invoke(context, "other", excluded))
                || !no.Equals(await mixed.Invoke(context, "other", new FloatTerm(90.5)))
                || !yes.Equals(await mixed.Invoke(context, "other", new FloatTerm(214.5))))
            {
                throw new InvalidOperationException(WrongGuard);
            }

            foreach (BeamModule module in new[] { closed, exposed, mixed })
            {
                if (!yes.Equals(await module.Invoke(context, "run", Term.A("Z")))
                    || !yes.Equals(await module.Invoke(context, "run", Term.A("À")))
                    || !no.Equals(await module.Invoke(context, "run", Term.A("×")))
                    || !no.Equals(await module.Invoke(context, "run", Term.A("["))))
                {
                    throw new InvalidOperationException(WrongGuard);
                }
            }

            return Nil.Value;
        });
    }

    private static BeamModule Classify(string source, string code, string image) =>
        BeamCompiledPassChecks.Compile(
            "classify_pipeline",
            source,
            [],
            code,
            image
        );
}
