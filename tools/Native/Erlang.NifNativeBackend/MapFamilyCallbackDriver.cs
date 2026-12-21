using System.Security.Cryptography;
using System.Text.Json;
using Erlang.Compiler;
using Erlang.Differential;

namespace Erlang.NifNativeBackend;

internal static class MapFamilyCallbackDriver
{
    internal static async Task Run(string[] arguments)
    {
        Require(arguments.Length is 4 or 5 && OperatingSystem.IsWindows());
        bool ownedProfile516 = NativeOwnedProfile.Requested(arguments);
        Verify(arguments[0], arguments[1]);
        var admission = JsonSerializer.Deserialize<MapFamilyCallbackAdmission>(File.ReadAllBytes(arguments[0]))
            ?? throw new InvalidOperationException(MapFamilyCallbackNames.Broken);
        Require(admission.Status == MapFamilyCallbackNames.Admission);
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
        Require(planned.GetProperty(MapFamilyCallbackNames.ReceiptNativeSourceSha256).GetString() == admission.NativeSourceSha256);
        Require(planned.GetProperty(MapFamilyCallbackNames.ReceiptErlangSourceSha256).GetString() == admission.ErlangSourceSha256);
        using var build = JsonDocument.Parse(File.ReadAllBytes(admission.BuildReceiptPath));
        JsonElement receipt = build.RootElement;
        Require(receipt.GetProperty(MapFamilyCallbackNames.ReceiptStatus).GetString() == MapFamilyCallbackNames.Build);
        Require(receipt.GetProperty(MapFamilyCallbackNames.ReceiptPinnedCommit).GetString() == MapFamilyCallbackNames.Pin);
        Require(receipt.GetProperty(MapFamilyCallbackNames.ReceiptPlanSha256).GetString() == admission.PlanSha256);
        Require(receipt.GetProperty(MapFamilyCallbackNames.ReceiptLibrarySha256).GetString() == admission.LibrarySha256);
        Require(receipt.GetProperty(MapFamilyCallbackNames.ReceiptNativeSourceSha256).GetString() == admission.NativeSourceSha256);
        Require(receipt.GetProperty(MapFamilyCallbackNames.ReceiptErlangSourceSha256).GetString() == admission.ErlangSourceSha256);
        Require(receipt.GetProperty(MapFamilyCallbackNames.ReceiptCompileExitCode).GetInt32() == 0 && receipt.GetProperty(MapFamilyCallbackNames.ReceiptLinkExitCode).GetInt32() == 0);
        Require(receipt.GetProperty(MapFamilyCallbackNames.CompiledSourceField).GetString() == admission.NativeSourceSha256);
        string route = arguments[3];
        Require(route is MapFamilyCallbackNames.Ordinary or MapFamilyCallbackNames.Reviewed);
        string output = Path.GetFullPath(arguments[2]);
        Require(!Directory.Exists(output) && Path.IsPathFullyQualified(admission.LibraryPath));
        Require(admission.LibraryPath.EndsWith(MapFamilyCallbackNames.LibrarySuffix, StringComparison.OrdinalIgnoreCase));
        Require(MapFamilyNativeModuleHandle.Find(library) == 0);
        Directory.CreateDirectory(output);
        int environments = NifNativeCallEnvironment.ActiveCount;
        long buffers = NifNativeBinaryStorage.LiveBufferCount;
        int nativeOwned = NifNativeBinaryRegistry.NativeOwnedCount;
        int reviewedPolicyCalls = 0;
        int expectedPolicyCalls = route == MapFamilyCallbackNames.Reviewed ? 1 : 0;
        using var compiled = GeneratedModuleCompiler.Compile(File.ReadAllText(admission.ErlangSourcePath));
        await using (var runtime = NativeOwnedProfile.Create(ownedProfile516))
        {
            Require(runtime.OwnedTermsPilot506 == ownedProfile516);
            compiled.Definition.Register(runtime.Modules);
            var image = runtime.Modules.CurrentCodeImage(MapFamilyCallbackNames.Module)
                ?? throw new InvalidOperationException(MapFamilyCallbackNames.Broken);
            if (route == MapFamilyCallbackNames.Reviewed)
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
                        MapFamilyCallbackNames.Load,
                        context,
                        [Term.String(library[..^MapFamilyCallbackNames.LibrarySuffix.Length])]
                    );
                    File.WriteAllBytes(Path.Combine(output, MapFamilyCallbackNames.Loaded), ExternalTermFormat.Encode(loaded));
                    Require(loaded.Equals(Term.A(MapFamilyCallbackNames.Ok)));
                    Require(Volatile.Read(ref reviewedPolicyCalls) == expectedPolicyCalls);
                    Require(MapFamilyNativeModuleHandle.Find(library) != 0);
                    Term observed = await Execution.InvokeAsync(
                        compiled.Definition,
                        MapFamilyCallbackNames.Run,
                        context,
                        []
                    );
                    Require(MapFamilyNativeModuleHandle.Find(library) != 0);
                    Term defaultEncoded = await runtime.Modules.Call(
                        context,
                        MapFamilyCallbackNames.Erlang,
                        MapFamilyCallbackNames.TermToBinary,
                        observed,
                        Term.List(Term.Tuple(Term.A(MapFamilyCallbackNames.MinorVersion), Term.I(MapFamilyCallbackNames.EtfMinorVersion)))
                    );
                    File.WriteAllBytes(Path.Combine(output, MapFamilyCallbackNames.DefaultRaw), ((BitString)defaultEncoded).ToArray());
                    Term encoded = await runtime.Modules.Call(
                        context,
                        MapFamilyCallbackNames.Erlang,
                        MapFamilyCallbackNames.TermToBinary,
                        observed,
                        Term.List(
                            Term.A(MapFamilyCallbackNames.Deterministic),
                            Term.Tuple(Term.A(MapFamilyCallbackNames.MinorVersion), Term.I(MapFamilyCallbackNames.EtfMinorVersion))
                        )
                    );
                    File.WriteAllBytes(Path.Combine(output, MapFamilyCallbackNames.Raw), ((BitString)encoded).ToArray());
                    Require(observed is TupleTerm { Items.Count: MapFamilyCallbackNames.ObservationGroups });
                }
                );
            }
            finally
            {
                await image.NifBindings.RetireAsync().WaitAsync(NifNativeHarnessNames.Deadline);
            }
        }
        Require(MapFamilyNativeModuleHandle.Find(library) == 0);
        Require(Volatile.Read(ref reviewedPolicyCalls) == expectedPolicyCalls);
        Require(NifNativeCallEnvironment.ActiveCount == environments);
        Require(NifNativeBinaryStorage.LiveBufferCount == buffers && NifNativeBinaryRegistry.NativeOwnedCount == nativeOwned);
        Verify(admission.LibraryPath, admission.LibrarySha256);
        File.WriteAllText(
            Path.Combine(output, MapFamilyCallbackNames.Completion),
            JsonSerializer.Serialize(new
            {
                Status = MapFamilyCallbackNames.Retired,
                Route = route,
                OwnedTermsPilot506 = ownedProfile516,
                ReviewedPolicyInvocationCount = Volatile.Read(ref reviewedPolicyCalls),
                AdmissionSha256 = arguments[1],
                admission.BuildReceiptSha256,
                admission.LibrarySha256,
                ReturnedSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(output, MapFamilyCallbackNames.Raw)))),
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
            throw new InvalidOperationException(MapFamilyCallbackNames.Broken);
    }
}
