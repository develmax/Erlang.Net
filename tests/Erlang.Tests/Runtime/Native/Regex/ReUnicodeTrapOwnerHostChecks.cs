using System.Text;
using Erlang;

namespace Erlang.Tests;

internal static class ReUnicodeTrapOwnerHostChecks
{
    internal static async Task Run()
    {
        // Independent fresh owners: no source image first; explicit non-BEAM stand-ins second.
        await Refused(false);
        await Refused(true);
    }

    private static async Task Refused(bool substitute)
    {
        await using var runtime = new ProcessRuntime();
        RuntimeRegexEngine411 engine = await RuntimeNativePrimitiveProviders.RegisterRegexAsync411(
            runtime, runtime.Modules, RegexNativeAccess.Admission());
        int wrapperCalls = 0;
        if (substitute)
            await runtime.InitializeModulesAsync(registry =>
            {
                registry.Register(
                    ReUnicodeOriginalNames.Re,
                    ReUnicodeOriginalNames.UnicodeCompile,
                    2,
                    (_, _) =>
                    {
                        Interlocked.Increment(ref wrapperCalls);

                        return ValueTask.FromResult<Term>(Term.A(ReUnicodeOriginalNames.UnexpectedWrapper));
                    }
                );
                registry.Register(
                    ReUnicodeOriginalNames.Re,
                    ReUnicodeOriginalNames.UnicodeRun,
                    3,
                    (_, _) =>
                    {
                        Interlocked.Increment(ref wrapperCalls);

                        return ValueTask.FromResult<Term>(Term.A(ReUnicodeOriginalNames.UnexpectedWrapper));
                    }
                );
                ReUnicodeOriginalAccess.Require(registry.SourceOwner(ReUnicodeOriginalNames.Re,
                    ReUnicodeOriginalNames.UnicodeCompile, 2) is not PreparedBeamImage);
                ReUnicodeOriginalAccess.Require(registry.SourceOwner(ReUnicodeOriginalNames.Re,
                    ReUnicodeOriginalNames.UnicodeRun, 3) is not PreparedBeamImage);
            });
        try
        {
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            await actor.InvokeAsync(async context =>
            {
                Term unicode = Term.List(Term.A(RegexNativeNames.Unicode));
                var beforeCompile = engine.Report;
                bool compileRefused = false;
                try
                {
                    await engine.CompileAsync(context, Term.String(ReUnicodeOriginalNames.BinaryPattern), unicode);
                }
                catch (NotSupportedException)
                {
                    compileRefused = true;
                }
                var afterCompile = engine.Report;
                ReUnicodeOriginalAccess.Require(compileRefused && afterCompile.Active == 0
                    && afterCompile.CodesCreated == beforeCompile.CodesCreated
                    && afterCompile.MatchDataCreated == beforeCompile.MatchDataCreated);
                Term pattern = RegexNativeAccess.Pattern(await engine.CompileAsync(context,
                    new BitString(Encoding.ASCII.GetBytes(ReUnicodeOriginalNames.BinaryPattern)), unicode));
                var beforeRun = engine.Report;
                bool runRefused = false;
                try
                {
                    await engine.RunAsync(
                        context,
                        Term.String(ReUnicodeOriginalNames.BinarySubject),
                        pattern,
                        Nil.Value
                    );
                }
                catch (NotSupportedException)
                {
                    runRefused = true;
                }
                var afterRun = engine.Report;
                ReUnicodeOriginalAccess.Require(runRefused && afterRun.Active == 0
                    && afterRun.RetainedCodes == beforeRun.RetainedCodes
                    && afterRun.CodesCreated == beforeRun.CodesCreated
                    && afterRun.CodesFreed == beforeRun.CodesFreed
                    && afterRun.MatchDataCreated == beforeRun.MatchDataCreated);
                Term usable = await engine.RunAsync(
                    context,
                    new BitString(Encoding.ASCII.GetBytes(ReUnicodeOriginalNames.BinarySubject)),
                    pattern,
                    Nil.Value
                );
                ReUnicodeOriginalAccess.Require(usable.Equals(RegexNativeAccess.Match(0, 3)) && wrapperCalls == 0);

                return true;
            }).WaitAsync(ReUnicodeOriginalNames.Deadline);
        }
        finally
        {
            await runtime.DisposeAsync().AsTask().WaitAsync(ReUnicodeOriginalNames.Deadline);
        }
        RegexNativeAccess.Empty(engine);
    }
}
