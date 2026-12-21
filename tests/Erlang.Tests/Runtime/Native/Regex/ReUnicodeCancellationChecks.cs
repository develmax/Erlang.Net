using System.Text;
using System.Text.Json;
using Erlang;

namespace Erlang.Tests;

internal static class ReUnicodeCancellationChecks
{
    internal static async Task Run()
    {
        var observations = new List<object>();
        foreach (bool run in new[] { false, true })
            foreach (bool close in new[] { false, true })
                observations.Add(await Conversion(run, close));
        string output = Path.Combine(ReUnicodeCancellationNames.Output,
            Guid.NewGuid().ToString(ReUnicodeOriginalNames.GuidFormat));
        Directory.CreateDirectory(output);
        File.WriteAllText(
            Path.Combine(output, ReUnicodeCancellationNames.Receipt),
            JsonSerializer.Serialize(new { Passed = true, Profiles = observations })
        );
    }

    private static async Task<object> Conversion(bool run, bool close)
    {
        await using ProcessRuntime runtime = await RegexThreeOriginalChecks.Start(RegexThreeOriginalNames.Suite);
        RuntimeRegexEngine411 engine = ReUnicodeCancellationAccess.Engine(runtime);
        await using var controller = new RuntimeNodeFoundationHostActor(runtime);
        Term options = Term.List(Term.A(RegexNativeNames.Unicode));
        Term? pattern = null;
        if (run)
            pattern = await controller.InvokeAsync(async context => RegexNativeAccess.Pattern(
                await engine.CompileAsync(context,
                    new BitString(Encoding.ASCII.GetBytes(ReUnicodeOriginalNames.BinaryPattern)), options)));
        byte[] chunk = Enumerable.Repeat(ReUnicodeCancellationNames.Letter,
            ReUnicodeCancellationNames.ChunkBytes).ToArray();
        Term input = Nil.Value;
        for (int index = 0; index < ReUnicodeCancellationNames.Chunks; index++)
            input = new Cons(new BitString(chunk), input);
        var before = engine.Report;
        object reOwner = runtime.Modules.SourceOwner(ReUnicodeOriginalNames.Re,
            run ? ReUnicodeOriginalNames.UnicodeRun : ReUnicodeOriginalNames.UnicodeCompile, run ? 3 : 2)!;
        object unicodeOwner = runtime.Modules.SourceOwner(ReUnicodeCancellationNames.Unicode,
            ReUnicodeCancellationNames.Convert, 1)!;
        ReUnicodeOriginalAccess.Require(reOwner is PreparedBeamImage && unicodeOwner is PreparedBeamImage);
        var entered = new TaskCompletionSource<ProcessContext>(TaskCreationOptions.RunContinuationsAsynchronously);
        var outcome = new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously);
        var unwound = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ProcessHandle worker = runtime.Spawn(async context =>
        {
            entered.TrySetResult(context);
            try
            {
                Term value = run ? await engine.RunAsync(
                    context,
                    input,
                    pattern!,
                    Nil.Value
                )
                    : await engine.CompileAsync(context, input, options);
                outcome.TrySetResult(value);

                return value;
            }
            catch (Exception error)
            {
                outcome.TrySetException(error);
                throw;
            }
            finally
            {
                unwound.TrySetResult();
            }
        });
        ProcessContext active = await entered.Task.WaitAsync(ReUnicodeOriginalNames.Deadline);
        using var limit = new CancellationTokenSource(ReUnicodeOriginalNames.Deadline);
        while (ReUnicodeCancellationAccess.Work(active) < ReUnicodeCancellationNames.MinimumWork
            || !ReUnicodeCancellationAccess.HasOriginalLease(active, reOwner)
            || !ReUnicodeCancellationAccess.HasOriginalLease(active, unicodeOwner))
        {
            limit.Token.ThrowIfCancellationRequested();
            ReUnicodeOriginalAccess.Require(!outcome.Task.IsCompleted && !worker.Completion.IsCompleted);
            await Task.Yield();
        }
        var during = engine.Report;
        long observedWork = ReUnicodeCancellationAccess.Work(active);
        ReUnicodeOriginalAccess.Require(during.Active > 0 && during.CodesCreated == before.CodesCreated
            && during.MatchDataCreated == before.MatchDataCreated && !outcome.Task.IsCompleted);
        if (close)
            await runtime.DisposeAsync().AsTask().WaitAsync(ReUnicodeOriginalNames.Deadline);
        else
            await controller.Invoke(context =>
            {
                runtime.Exit(context, worker.Pid, Term.A(ReUnicodeCancellationNames.Kill));

                return true;
            });
        Term exit = await worker.Completion.WaitAsync(ReUnicodeOriginalNames.Deadline);
        if (!close)
            ReUnicodeOriginalAccess.Require(exit.Equals(Term.A(ProcessExitReasons.Killed)));
        await unwound.Task.WaitAsync(ReUnicodeOriginalNames.Deadline);
        await LibrarySelectionCancellationPhaseAccess.Unwound(active).WaitAsync(ReUnicodeOriginalNames.Deadline);
        bool canceled = false;
        try
        {
            await outcome.Task;
        }
        catch (OperationCanceledException)
        {
            canceled = true;
        }
        ReUnicodeOriginalAccess.Require(canceled && LibrarySelectionCancellationPhaseAccess.ActiveLeases(active) == 0
            && engine.Report.Active == 0);
        if (!close && run)
            await controller.InvokeAsync(async context =>
            {
                Term usable = await engine.RunAsync(
                    context,
                    new BitString(Encoding.ASCII.GetBytes(ReUnicodeOriginalNames.BinarySubject)),
                    pattern!,
                    Nil.Value
                );
                ReUnicodeOriginalAccess.Require(usable.Equals(RegexNativeAccess.Match(0, 3)));

                return true;
            });
        await controller.DisposeAsync();
        await runtime.DisposeAsync().AsTask().WaitAsync(ReUnicodeOriginalNames.Deadline);
        RegexNativeAccess.Empty(engine);

        return new
        {
            Run = run,
            OwnerClose = close,
            ReductionsAtPhase = observedWork,
            OriginalReAndUnicodeLeases = true,
            Before = before,
            During = during,
            After = engine.Report,
            Canceled = canceled,
            Exit = exit.ToString(),
            ActiveCodeLeasesAfter = LibrarySelectionCancellationPhaseAccess.ActiveLeases(active)
        };
    }
}
