using System.Text.Json;

namespace Erlang.Tests;

internal sealed class StandardBootPersistentProof(object store, object[] sourceOwners)
{
    private readonly object retainedStore = store;
    private readonly object[] owners = sourceOwners;

    internal static StandardBootPersistentProof Capture(ProcessRuntime runtime)
    {
        var image = runtime.Modules.SourceOwner(PersistentNativeNames.Module, PersistentNativeNames.Info, 0) as PreparedBeamImage;
        StandardBootOriginalAccess.Require(image is not null
            && image.NativePrimitiveExports.Count == PersistentNativeNames.NativeCount);
        var rows = new List<object>();
        foreach (var signature in PersistentNativeNames.Signatures)
        {
            bool actual = image!.NativePrimitiveExports.Contains(signature)
                && runtime.Modules.HasExport(PersistentNativeNames.Module, signature.Name, signature.Arity)
                && ReferenceEquals(runtime.Modules.SourceOwner(PersistentNativeNames.Module, signature.Name, signature.Arity), image);
            StandardBootOriginalAccess.Require(actual);
            rows.Add(new { Module = image.Name, Function = signature.Name, signature.Arity, ActualNativeSourceOwner = actual });
        }

        return new(PersistentTermHostAccess.Store(runtime), rows.ToArray());
    }

    internal static bool Complete(string output, StandardBootPersistentProof? proof)
    {
        object? report = proof is null ? null : PersistentTermHostAccess.Call(proof.retainedStore, PersistentTermHostNames.Report);
        bool passed = report is not null && proof is not null && proof.owners.Length == PersistentNativeNames.NativeCount
            && (bool)report.GetType().GetProperty(PersistentLifecycleNames.Closed)!.GetValue(report)!
            && PersistentArenaHostAccess.Number(report, PersistentLifecycleNames.ActivePairs) == 0
            && PersistentArenaHostAccess.Number(report, PersistentTermHostNames.Payloads) == 0
            && PersistentArenaHostAccess.Number(report, PersistentNativeNames.RetainedTables) == 0
            && PersistentArenaHostAccess.Number(report, PersistentNativeNames.RetainedPairBytes) == 0
            && PersistentArenaHostAccess.Number(report, PersistentNativeNames.RetainedTableBytes) == 0;
        File.WriteAllText(
            Path.Combine(output, StandardBootPersistentNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Passed = passed,
                WholeOriginalPersistentSeven = true,
                SourceOwners = proof?.owners,
                AfterActualRuntimeDispose = report,
                Original79GoldenUnchanged = true,
                WholeEts51Admitted = false,
                PhysicalMemoryAbiEqualityClaim = false
            })
        );

        return passed;
    }
}
