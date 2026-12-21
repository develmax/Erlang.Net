using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Erlang.Differential;

namespace Erlang.Tests;

internal static class AtomicsInternalSendChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static async Task Run(
        string repository,
        string admission,
        string admissionSha,
        string metadataCompletion,
        string metadataSha,
        bool originalBeamWorker
    )
    {
        var receipt = OriginalAtomicsAdmissionReader.Read(repository, admission, admissionSha);
        var metadata = OriginalFloatMetadata.ReadProvider(
            repository,
            receipt.Worker.ProviderBeforePath,
            metadataCompletion,
            metadataSha
        );
        const string module = AtomicsInternalSendNames.Module;
        string fixture = Path.Combine(repository, AtomicsInternalSendNames.Fixture);
        using var wrapper = GeneratedModuleCompiler.Compile(File.ReadAllText(fixture), Path.GetFileName(fixture));
        using var sourceWorker = originalBeamWorker ? null : GeneratedModuleCompiler.Compile(
            PrepareSourceWorker(File.ReadAllText(OriginalAtomicsAdmissionReader.Resolve(repository, receipt.Worker.WorkerSourcePath))),
            AtomicsInternalSendNames.WorkerFile
        );
        ProcessRuntime? runtime = null;
        RuntimeNodeFoundationHostActor? observer = null;
        ProcessHandle? child = null;
        object[] savedEntries = [];
        var failures = new List<Exception>();
        try
        {
            runtime = OwnedGuestRuntimeFactory.Create(true, metadata);
            await DebugSameHostAccess.Initialize(runtime);
            await runtime.InitializeModulesAsync(registry =>
{
    RuntimeBootstrapDebugSharing425.Register(runtime, registry);
    RuntimeBootstrapAtomics.Register(runtime, registry);
});
            PreparedBeamImage[] stocks = OriginalAtomicsImages.Prepare(runtime, repository, receipt);
            byte[] subjectBytes = File.ReadAllBytes(OriginalAtomicsAdmissionReader.Resolve(repository, receipt.Worker.BeamPath));
            var subject = runtime.Modules.PrepareBeam(subjectBytes, new BeamDependencySelection(DynamicApplyBoundaryImports.Read(subjectBytes)));
            byte[] workerBytes = File.ReadAllBytes(OriginalAtomicsAdmissionReader.Resolve(repository, receipt.Worker.WorkerBeamPath));
            var worker = originalBeamWorker ? runtime.Modules.PrepareBeam(workerBytes, new BeamDependencySelection(DynamicApplyBoundaryImports.Read(workerBytes))) : null;
            Require(subject.Name == OriginalAtomicsChildNames.Subject && subject.OriginalBeamSha256 == receipt.Worker.BeamSha256 && !subject.HasOnLoad && subject.NativePrimitiveExports.Count == 0);
            if (worker is not null) Require(worker.Name == OriginalReferenceNames.Worker && worker.OriginalBeamSha256 == receipt.Worker.WorkerBeamSha256 && !worker.HasOnLoad && worker.NativePrimitiveExports.Count == 0);
            Require(runtime.Modules.PublishPreparedBeam(worker is null ? [.. stocks, subject] : [.. stocks, subject, worker]).Status == BeamPublicationStatus.Published);
            sourceWorker?.Definition.Register(runtime.Modules);
            wrapper.Definition.Register(runtime.Modules);
            observer = new(runtime);
            ProcessContext observing = await observer.Ready.WaitAsync(OriginalReferenceNames.Deadline);
            ProcessRuntime actual = runtime;
            Pid parent = observing.Self;
            child = runtime.Spawn(async context => await actual.Modules.Call(
                context,
                module,
                "run",
                parent
            ));
            await observer.InvokeAsync(async context => await context.ReceiveAsync(
                message => message is TupleTerm { Items.Count: 2 } t
                && t.Items[0].Equals(Term.A(AtomicsInternalSendNames.Held)) && t.Items[1].Equals(child.Pid) ? message : null,
                OriginalReferenceNames.Deadline
            ));
            // Diagnostic references only. No host carrier/native pin is minted,
            // and no original resource term crosses the guest->host boundary.
            object resources = runtime.ReferenceResources;
            object gate = resources.GetType().GetField(AtomicsInternalSendNames.Gate, Members)!.GetValue(resources)!;
            lock (gate)
            {
                var entries = (IDictionary)resources.GetType().GetField(AtomicsInternalSendNames.Entries, Members)!.GetValue(resources)!;
                savedEntries = entries.Values.Cast<object>().ToArray();
            }
            Require(savedEntries.Length != 0 && runtime.AtomicsStorage413.LiveArrays != 0);
            Console.Error.WriteLine($"{AtomicsInternalSendNames.Held}: entries={savedEntries.Length}, arrays={runtime.AtomicsStorage413.LiveArrays}, originalBeamWorker={originalBeamWorker}");
            runtime.Send(child.Pid, Term.A(AtomicsInternalSendNames.Drop));
            Require((await child.Completion.WaitAsync(OriginalReferenceNames.Deadline)).Equals(Term.A(AtomicsInternalSendNames.NormalExit)));
            Console.Error.WriteLine(AtomicsInternalSendNames.GuestCompleted);
            using var deadline = new CancellationTokenSource(OriginalReferenceNames.Deadline);
            while (runtime.AtomicsStorage413.LiveArrays != 0) await Task.Delay(AtomicsInternalSendNames.PollMilliseconds, deadline.Token);
            Require(runtime.AtomicsStorage413.OwnedNativeBytes == 0);
            GC.KeepAlive(savedEntries);
        }
        catch (Exception error)
        {
            failures.Add(error);
        }
        finally
        {
            // Whole-VM close invalidates legacy/public Host fallbacks and clears
            // queues; a red deterministic-retirement check must not hang cleanup.
            if (runtime is not null) try
                {
                    await runtime.DisposeAsync().AsTask().WaitAsync(OriginalReferenceNames.Deadline);
                }
                catch (Exception error)
                {
                    failures.Add(error);
                }
            if (observer is not null) try
                {
                    await observer.DisposeAsync().AsTask().WaitAsync(OriginalReferenceNames.Deadline);
                }
                catch (Exception error)
                {
                    failures.Add(error);
                }
            GC.KeepAlive(savedEntries);
        }
        if (failures.Count == 1) ExceptionDispatchInfo.Capture(failures[0]).Throw();
        if (failures.Count > 1) throw new AggregateException(failures);
    }

    private static string PrepareSourceWorker(string source)
    {
        int first = source.IndexOf(AtomicsInternalSendNames.ModuleMacro, StringComparison.Ordinal);
        Require(first >= 0 && first == source.LastIndexOf(AtomicsInternalSendNames.ModuleMacro, StringComparison.Ordinal));
        int dynamicCall = source.IndexOf(AtomicsInternalSendNames.DynamicSubjectCall, StringComparison.Ordinal);
        Require(dynamicCall >= 0 && dynamicCall == source.LastIndexOf(AtomicsInternalSendNames.DynamicSubjectCall, StringComparison.Ordinal));

        return source.Replace(AtomicsInternalSendNames.ModuleMacro, OriginalReferenceNames.Worker, StringComparison.Ordinal)
            .Replace(AtomicsInternalSendNames.DynamicSubjectCall, AtomicsInternalSendNames.AppliedSubjectCall, StringComparison.Ordinal);
    }

    private static void Require(bool value)
    {
        if (!value) throw new InvalidDataException(AtomicsInternalSendNames.Failure);
    }
}
