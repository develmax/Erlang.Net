using System.Security.Cryptography;
using System.Text.Json;
using Erlang.Compiler;
using Erlang.Differential;

namespace Erlang.NifNativeBackend;

internal static class MapMaterializedCallbackDriver
{
    internal static async Task Run(string[] arguments)
    {
        Require(arguments.Length is 4 or 5 && OperatingSystem.IsWindows());
        bool ownedProfile516 = NativeOwnedProfile.Requested(arguments);
        Verify(arguments[0], arguments[1]);
        var admission = JsonSerializer.Deserialize<MapMaterializedCallbackAdmission>(File.ReadAllBytes(arguments[0]))
            ?? throw new InvalidOperationException(MapMaterializedCallbackNames.Broken);
        Require(admission.Status == MapMaterializedCallbackNames.Admission);
        foreach (string path in new[] { admission.BuildReceiptPath, admission.PlanPath, admission.LibraryPath, admission.NativeSourcePath, admission.ErlangSourcePath })
            Require(Path.IsPathFullyQualified(path));
        string library = Path.GetFullPath(admission.LibraryPath);
        Verify(admission.BuildReceiptPath, admission.BuildReceiptSha256);
        Verify(admission.PlanPath, admission.PlanSha256);
        Verify(admission.LibraryPath, admission.LibrarySha256);
        Verify(admission.NativeSourcePath, admission.NativeSourceSha256);
        Verify(admission.ErlangSourcePath, admission.ErlangSourceSha256);
        using var plan = JsonDocument.Parse(File.ReadAllBytes(admission.PlanPath));
        JsonElement planned = plan.RootElement;
        Require(planned.GetProperty(MapMaterializedCallbackNames.ReceiptNativeSourceSha256).GetString() == admission.NativeSourceSha256);
        Require(planned.GetProperty(MapMaterializedCallbackNames.ReceiptErlangSourceSha256).GetString() == admission.ErlangSourceSha256);
        using var build = JsonDocument.Parse(File.ReadAllBytes(admission.BuildReceiptPath));
        JsonElement receipt = build.RootElement;
        Require(receipt.GetProperty(MapMaterializedCallbackNames.ReceiptStatus).GetString() == MapMaterializedCallbackNames.Build);
        Require(receipt.GetProperty(MapMaterializedCallbackNames.ReceiptPinnedCommit).GetString() == MapMaterializedCallbackNames.Pin);
        Require(receipt.GetProperty(MapMaterializedCallbackNames.ReceiptPlanSha256).GetString() == admission.PlanSha256);
        Require(receipt.GetProperty(MapMaterializedCallbackNames.ReceiptLibrarySha256).GetString() == admission.LibrarySha256);
        Require(receipt.GetProperty(MapMaterializedCallbackNames.ReceiptNativeSourceSha256).GetString() == admission.NativeSourceSha256);
        Require(receipt.GetProperty(MapMaterializedCallbackNames.ReceiptErlangSourceSha256).GetString() == admission.ErlangSourceSha256);
        Require(receipt.GetProperty(MapMaterializedCallbackNames.ReceiptCompileExitCode).GetInt32() == 0 && receipt.GetProperty(MapMaterializedCallbackNames.ReceiptLinkExitCode).GetInt32() == 0);
        Require(receipt.GetProperty(MapMaterializedCallbackNames.CompiledSourceField).GetString() == admission.NativeSourceSha256);
        string route = arguments[3];
        Require(route is MapMaterializedCallbackNames.Ordinary or MapMaterializedCallbackNames.Reviewed);
        string output = Path.GetFullPath(arguments[2]);
        Require(!Directory.Exists(output) && Path.IsPathFullyQualified(admission.LibraryPath));
        Require(admission.LibraryPath.EndsWith(MapMaterializedCallbackNames.LibrarySuffix, StringComparison.OrdinalIgnoreCase));
        Require(MapMaterializedNativeModuleHandle.Find(library) == 0);
        Directory.CreateDirectory(output);
        int environments = NifNativeCallEnvironment.ActiveCount;
        long buffers = NifNativeBinaryStorage.LiveBufferCount;
        int nativeOwned = NifNativeBinaryRegistry.NativeOwnedCount;
        int reviewedPolicyCalls = 0;
        int expectedPolicyCalls = route == MapMaterializedCallbackNames.Reviewed ? 1 : 0;
        using var compiled = GeneratedModuleCompiler.Compile(File.ReadAllText(admission.ErlangSourcePath));
        await using (var runtime = NativeOwnedProfile.Create(ownedProfile516))
        {
            Require(runtime.OwnedTermsPilot506 == ownedProfile516);
            compiled.Definition.Register(runtime.Modules);
            var image = runtime.Modules.CurrentCodeImage(MapMaterializedCallbackNames.Module)
                ?? throw new InvalidOperationException(MapMaterializedCallbackNames.Broken);
            if (route == MapMaterializedCallbackNames.Reviewed)
                runtime.Modules.InstallReviewedNativeExecutionPolicy(path =>
                {
                    Interlocked.Increment(ref reviewedPolicyCalls);
                    Require(string.Equals(Path.GetFullPath(path), library, StringComparison.OrdinalIgnoreCase));

                    return new NifNativeReviewedBasicAbi(library, admission.LibrarySha256, admission.BuildReceiptSha256);
                });
            try
            {
                await NifNativeHarness.Context(
                    runtime,
                    async context =>
                {
                    Term loaded = await Execution.InvokeAsync(
                        compiled.Definition,
                        MapMaterializedCallbackNames.Load,
                        context,
                        [Term.String(library[..^MapMaterializedCallbackNames.LibrarySuffix.Length])]
                    );
                    File.WriteAllBytes(Path.Combine(output, MapMaterializedCallbackNames.Loaded), ExternalTermFormat.Encode(loaded));
                    Require(loaded.Equals(Term.A(MapMaterializedCallbackNames.Ok)));
                    Require(Volatile.Read(ref reviewedPolicyCalls) == expectedPolicyCalls);
                    Require(MapMaterializedNativeModuleHandle.Find(library) != 0);
                    Term observed = await Execution.InvokeAsync(
                        compiled.Definition,
                        MapMaterializedCallbackNames.Run,
                        context,
                        []
                    );
                    Require(MapMaterializedNativeModuleHandle.Find(library) != 0);
                    Term defaultEncoded = await runtime.Modules.Call(
                        context,
                        MapMaterializedCallbackNames.Erlang,
                        MapMaterializedCallbackNames.TermToBinary,
                        observed,
                        Term.List(Term.Tuple(Term.A(MapMaterializedCallbackNames.MinorVersion), Term.I(MapMaterializedCallbackNames.EtfMinorVersion)))
                    );
                    File.WriteAllBytes(Path.Combine(output, MapMaterializedCallbackNames.DefaultRaw), ((BitString)defaultEncoded).ToArray());
                    Term encoded = await runtime.Modules.Call(
                        context,
                        MapMaterializedCallbackNames.Erlang,
                        MapMaterializedCallbackNames.TermToBinary,
                        observed,
                        Term.List(
                            Term.A(MapMaterializedCallbackNames.Deterministic),
                            Term.Tuple(Term.A(MapMaterializedCallbackNames.MinorVersion), Term.I(MapMaterializedCallbackNames.EtfMinorVersion))
                        )
                    );
                    File.WriteAllBytes(Path.Combine(output, MapMaterializedCallbackNames.Raw), ((BitString)encoded).ToArray());
                    Require(Cons.Items(observed).Count() == MapMaterializedCallbackNames.ObservationCases);
                }
                );
            }
            finally
            {
                await image.NifBindings.RetireAsync().WaitAsync(NifNativeHarnessNames.Deadline);
            }
        }
        Require(MapMaterializedNativeModuleHandle.Find(library) == 0);
        Require(Volatile.Read(ref reviewedPolicyCalls) == expectedPolicyCalls);
        Require(NifNativeCallEnvironment.ActiveCount == environments);
        Require(NifNativeBinaryStorage.LiveBufferCount == buffers && NifNativeBinaryRegistry.NativeOwnedCount == nativeOwned);
        Verify(admission.LibraryPath, admission.LibrarySha256);
        File.WriteAllText(
            Path.Combine(output, MapMaterializedCallbackNames.Completion),
            JsonSerializer.Serialize(new
            {
                Status = MapMaterializedCallbackNames.Retired,
                Route = route,
                OwnedTermsPilot506 = ownedProfile516,
                ReviewedPolicyInvocationCount = Volatile.Read(ref reviewedPolicyCalls),
                AdmissionSha256 = arguments[1],
                admission.BuildReceiptSha256,
                admission.LibrarySha256,
                ReturnedSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(output, MapMaterializedCallbackNames.Raw)))),
                EnvironmentBaselineRestored = true,
                BinaryOwnershipBaselineRestored = true,
                NativeModuleAbsentBeforeLoad = true,
                NativeModulePresentDuringInvocation = true,
                NativeModuleAbsentAfterRetirementAndRuntimeDisposal = true,
                OriginalComparisonExecuted = false,
                NoExpectedResultSeededFromManaged = true
            })
        );
    }

    private static void Verify(string path, string expected)
        => Require(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) == expected);

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(MapMaterializedCallbackNames.Broken);
    }
}
