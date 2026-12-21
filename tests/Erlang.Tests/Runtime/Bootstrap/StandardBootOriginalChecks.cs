using System.Text;
using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class StandardBootOriginalChecks
{
    internal static async Task Run(
        string output,
        string admission,
        bool includeCollectors = false,
        bool includeWholePersistent = false
    )
    {
        Directory.CreateDirectory(output);
        var observedFailures = new System.Collections.Concurrent.ConcurrentQueue<string>();
        EventHandler<System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs> observeFailure = (_, observation) =>
        {
            if (observation.Exception is not OperationCanceledException
                && observedFailures.Count < StandardBootOriginalNames.MaximumDiagnosticFailures)
                observedFailures.Enqueue(observation.Exception.ToString()
                    + (observation.Exception is ErlangException guest
                        ? StandardBootOriginalNames.GuestTracePrefix + guest.StackTraceTerm : string.Empty));
        };
        AppDomain.CurrentDomain.FirstChanceException += observeFailure;
        var errors = new List<object>();
        var captured = new Dictionary<string, (Term Value, byte[] Bytes)>();
        ProcessRuntime? runtime = null;
        StandardBootOriginalActor? actor = null;
        bool started = false, initIdentity = false;
        StandardBootCollectorsProof? collectors = null;
        StandardBootPersistentProof? persistent = null;
        object[] sourceOwners = [];
        try
        {
            using var receipt = JsonDocument.Parse(File.ReadAllBytes(admission));
            string installed = receipt.RootElement.GetProperty(StandardBootOriginalNames.InstalledRoot).GetString()!;
            foreach (string boot in new[] { StandardBootOriginalNames.BootFile, StandardBootOriginalNames.StartClean })
                StandardBootOriginalAccess.Require(File.ReadAllBytes(Path.Combine(installed, StandardBootOriginalNames.Bin, boot))
                    .AsSpan().SequenceEqual(StandardBootOriginalAccess.Resource(boot)));
            string ebin = Path.Combine(output, StandardBootOriginalNames.Ebin);
            Directory.CreateDirectory(ebin);
            foreach (string worker in new[] { StandardBootOriginalNames.Subject, StandardBootOriginalNames.Observer })
                File.WriteAllBytes(
                    Path.Combine(ebin, worker + StandardBootOriginalNames.Beam),
                    StandardBootOriginalAccess.Resource(worker + StandardBootOriginalNames.Beam)
                );
            runtime = await StandardBootOriginalRuntime.Create(admission, includeCollectors, includeWholePersistent);
            actor = new StandardBootOriginalActor(runtime);
            ProcessRuntime owner = runtime;
            StandardBootOriginalActor caller = actor;
            _ = await caller.InvokeAsync(async context => await owner.Modules.Call(context,
                StandardBootOriginalNames.PrimFile, StandardBootOriginalNames.OnLoad));
            string[] arguments = [StandardBootOriginalNames.RootOption, installed,
                StandardBootOriginalNames.BinOption, Path.Combine(installed, StandardBootOriginalNames.ErtsBin),
                StandardBootOriginalNames.BootOption, Path.Combine(installed, StandardBootOriginalNames.Bin, StandardBootOriginalNames.BootBase),
                StandardBootOriginalNames.ModeOption, StandardBootOriginalNames.Interactive,
                StandardBootOriginalNames.NoShell, StandardBootOriginalNames.NoInput,
                StandardBootOriginalNames.PathOption, ebin];
            using var deadline = new CancellationTokenSource(StandardBootOriginalNames.BootDeadline);
            RuntimeOtpBootSession session = await owner.StartOtpBootAsync(
                arguments.Select(argument => new BitString(Encoding.UTF8.GetBytes(argument))), deadline.Token);
            started = !session.Completion.IsCompleted;
            Term registered = await caller.InvokeAsync(async context => await owner.Modules.Call(
                context,
                StandardBootOriginalNames.Erts,
                StandardBootOriginalNames.Whereis,
                Term.A(StandardBootOriginalNames.Init)
            ));
            initIdentity = registered.Equals(session.InitializationProcess);
            StandardBootOriginalAccess.Require(started && initIdentity);
            if (Environment.GetEnvironmentVariable("ERLANG_TEST_COMMENT_SCAN_STANDARD_BOOT") == "1")
            {
                int matched = await ErlCommentScanBootChecks.Verify(owner, caller, output);
                File.WriteAllText(Path.Combine(output, "comment-scan-passed.txt"), $"{matched} successful OTP-file-service comparisons.");

                return;
            }
            if (includeCollectors)
                collectors = await StandardBootCollectorsProof.Capture(owner);
            if (includeWholePersistent)
                persistent = StandardBootPersistentProof.Capture(owner);

            async Task Capture(string file, Func<ProcessContext, Task<Term>> route)
            {
                try
                {
                    Term value = await caller.InvokeAsync(route);
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        StandardBootOriginalNames.Erts,
                        StandardBootOriginalNames.Encode,
                        value
                    ));
                    byte[] bytes = wire.ToArray();
                    captured.Add(file, (value, bytes));
                    File.WriteAllBytes(Path.Combine(output, StandardBootOriginalNames.ActualPrefix + file), bytes);
                    File.WriteAllText(
                        Path.Combine(output, StandardBootOriginalNames.ActualPrefix + file + StandardBootOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
                finally
                {
                    File.WriteAllText(
                        Path.Combine(output, StandardBootOriginalNames.DiagnosticFailures),
                        JsonSerializer.Serialize(observedFailures.ToArray())
                    );
                }
            }
            await Capture(
                StandardBootOriginalNames.Values,
                async context => await owner.Modules.Call(context,
                StandardBootOriginalNames.Observer, StandardBootOriginalNames.Run)
            );
            await Capture(
                StandardBootOriginalNames.StackValues,
                async context => await owner.Modules.Call(context,
                StandardBootOriginalNames.Observer, StandardBootOriginalNames.Stacks)
            );
            await Capture(
                StandardBootOriginalNames.Proof,
                async context =>
            {
                Term status = await owner.Modules.Call(context, StandardBootOriginalNames.Init, StandardBootOriginalNames.GetStatus);
                Term script = await owner.Modules.Call(context, StandardBootOriginalNames.Init, StandardBootOriginalNames.ScriptId);

                async Task<Term> IsRegisteredPid(string name)
                {
                    Term process = await owner.Modules.Call(
                        context,
                        StandardBootOriginalNames.Erts,
                        StandardBootOriginalNames.Whereis,
                        Term.A(name)
                    );

                    return await owner.Modules.Call(
                        context,
                        StandardBootOriginalNames.Erts,
                        StandardBootOriginalNames.IsPid,
                        process
                    );
                }

                return Term.Tuple(
                    status,
                    script,
                    await IsRegisteredPid(StandardBootOriginalNames.Init),
                    await IsRegisteredPid(StandardBootOriginalNames.ApplicationController),
                    await IsRegisteredPid(StandardBootOriginalNames.KernelSupervisor)
                );
            }
            );
            sourceOwners = owner.Modules.Exports.Where(export => export.Module == StandardBootOriginalNames.Init
                    || export.Module == StandardBootOriginalNames.Observer || export.Module == StandardBootOriginalNames.Subject)
                .Select(export => (object)new
                {
                    export.Module,
                    export.Function,
                    export.Arity,
                    SourceOwned = owner.Modules.SourceOwner(export.Module, export.Function, export.Arity) is PreparedBeamImage
                }).ToArray();
        }
        catch (Exception error)
        {
            errors.Add(new { PreparationOrBoot = error.ToString() });
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= observeFailure;
            File.WriteAllText(
                Path.Combine(output, StandardBootOriginalNames.DiagnosticFailures),
                JsonSerializer.Serialize(observedFailures.ToArray())
            );
            if (actor is not null)
                try
                {
                    await actor.DisposeAsync();
                }
                catch (Exception error)
                {
                    errors.Add(new { ActorCleanup = error.ToString() });
                }
            if (runtime is not null)
                try
                {
                    await runtime.DisposeAsync();
                }
                catch (Exception error)
                {
                    errors.Add(new { RuntimeCleanup = error.ToString() });
                }
        }
        if (includeCollectors)
            try
            {
                if (!StandardBootCollectorsProof.Complete(output, runtime, collectors))
                    errors.Add(new { CollectorLifecycle = StandardBootCollectorsNames.Failure });
            }
            catch (Exception error)
            {
                errors.Add(new { CollectorLifecycle = error.ToString() });
            }
        if (includeWholePersistent)
            try
            {
                if (!StandardBootPersistentProof.Complete(output, persistent))
                    errors.Add(new { PersistentLifecycle = StandardBootPersistentNames.Failure });
            }
            catch (Exception error)
            {
                errors.Add(new { PersistentLifecycle = error.ToString() });
            }
        // Expected observations remain passive and are decoded only after all execution and cleanup.
        var differences = new List<object>();
        var whole = new Dictionary<string, bool>();
        var raw = new Dictionary<string, bool>();
        int examined = 0, equal = 0;
        foreach (string file in new[] { StandardBootOriginalNames.Values, StandardBootOriginalNames.StackValues, StandardBootOriginalNames.Proof })
        {
            byte[] bytes = StandardBootOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, StandardBootOriginalNames.ExpectedPrefix + file), bytes);
            File.WriteAllText(
                Path.Combine(output, StandardBootOriginalNames.ExpectedPrefix + file + StandardBootOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Value);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            if (file == StandardBootOriginalNames.Values)
                equal += IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Value,
                    file,
                    StandardBootOriginalNames.Rows,
                    differences,
                    ref examined
                );
            else if (file == StandardBootOriginalNames.StackValues)
                equal += IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Value,
                    StandardBootOriginalNames.Rows,
                    differences,
                    ref examined
                );
            else
            {
                examined++;
                if (whole[file]) equal++;
                else differences.Add(new
                {
                    Scope = file,
                    Original = OwnedFunctionOriginalTerms.Typed(expected),
                    Actual = OwnedFunctionOriginalTerms.Typed(actual.Value)
                });
            }
        }
        File.WriteAllText(
            Path.Combine(output, StandardBootOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = StandardBootOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                ActualNotifyWhenStarted = started,
                ActualRegisteredInitMatchesSession = initIdentity,
                SourceOwners = sourceOwners,
                ProfileArity = 3,
                ExpectedDecodedAfterCleanup = true,
                SelfHaltingCaptureHarnessOmitted = true,
                ProofUsesRealQueries = true,
                Projection = false,
                StrictWholeLibraryClosureClaim = false,
                ApiOrFullContractPromotion = false
            })
        );
        StandardBootOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == StandardBootOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
