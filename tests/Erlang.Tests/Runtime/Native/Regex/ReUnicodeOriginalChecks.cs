using System.Security.Cryptography;
using System.Text.Json;
using Erlang;

namespace Erlang.Tests;

internal static class ReUnicodeOriginalChecks
{
    internal static async Task Whole()
    {
        string output = Path.Combine(ReUnicodeOriginalNames.Output, Guid.NewGuid().ToString(ReUnicodeOriginalNames.GuidFormat));
        Directory.CreateDirectory(output);
        var failures = new List<object>();
        var receipts = new List<object>();
        await using ProcessRuntime runtime = await RegexThreeOriginalChecks.Start(RegexThreeOriginalNames.Suite);
        var dependencies = new BeamDependencySelection(RegexThreeOriginalNames.OriginalModules.Concat(
            [RegexThreeOriginalNames.Erlang, ReUnicodeOriginalNames.Worker]));
        await PreparedBeamFixtureImages.PrepareAndPublishAsync(
            runtime,
            [ReUnicodeOriginalAccess.Read(ReUnicodeOriginalNames.WorkerImage)],
            dependencies,
            (registry, images) =>
            {
                PreparedBeamImage image = images.Single();
                ReUnicodeOriginalAccess.Require(image.NativePrimitiveExports.Count == 0 && registry.PublishPreparedBeam(image).Status == BeamPublicationStatus.Published);
                foreach (string route in new[] { ReUnicodeOriginalNames.Run, ReUnicodeOriginalNames.Stacks })
                    ReUnicodeOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(image.Name, route, 0), image));
                ReUnicodeOriginalAccess.Require(registry.SourceOwner(ReUnicodeOriginalNames.Re, ReUnicodeOriginalNames.UnicodeCompile, 2) is PreparedBeamImage);
                ReUnicodeOriginalAccess.Require(registry.SourceOwner(ReUnicodeOriginalNames.Re, ReUnicodeOriginalNames.UnicodeRun, 3) is PreparedBeamImage);
            }
        );
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Term? values = await Capture(
            runtime,
            actor,
            ReUnicodeOriginalNames.Run,
            ReUnicodeOriginalNames.Values,
            output,
            failures
        );
        Term? stacks = await Capture(
            runtime,
            actor,
            ReUnicodeOriginalNames.Stacks,
            ReUnicodeOriginalNames.StackValues,
            output,
            failures
        );
        int raw = 0, own = 0, authenticated = 0;
        foreach ((string file, string route, Term? actual) in new[]
        {
            (ReUnicodeOriginalNames.Values, ReUnicodeOriginalNames.Run, values),
            (ReUnicodeOriginalNames.StackValues, ReUnicodeOriginalNames.Stacks, stacks)
        })
        {
            byte[] bytes = ReUnicodeOriginalAccess.Read(file);
            File.WriteAllBytes(Path.Combine(output, ReUnicodeOriginalNames.ExpectedPrefix + file), bytes);
            Term expected = ExternalTermFormat.Decode(bytes); // Only after both guest routes captured.
            File.WriteAllText(
                Path.Combine(output, ReUnicodeOriginalNames.ExpectedPrefix + file + ReUnicodeOriginalNames.JsonSuffix),
                JsonSerializer.Serialize(IoPrintableOriginalTerms.Typed(expected))
            );
            if (actual is null) continue;
            if (route == ReUnicodeOriginalNames.Run)
            {
                var count = await ReUnicodeOriginalComparison.Rows(
                    runtime,
                    actor,
                    route,
                    Term.A(ReUnicodeOriginalNames.Default),
                    expected,
                    actual,
                    receipts,
                    failures
                );
                raw += count.Raw;
                own += count.OwnReference;
                authenticated += count.Authenticated;
            }
            else
            {
                Term[] expectedProfiles = Cons.Items(expected).ToArray(), actualProfiles = Cons.Items(actual).ToArray();
                Term[] labels = [Term.A(ReUnicodeOriginalNames.Default), Term.I(0), Term.I(1), Term.I(2), Term.I(8)];
                ReUnicodeOriginalAccess.Require(expectedProfiles.Length == labels.Length && actualProfiles.Length == labels.Length);
                for (int index = 0; index < labels.Length; index++)
                {
                    var e = (TupleTerm)expectedProfiles[index];
                    var a = (TupleTerm)actualProfiles[index];
                    ReUnicodeOriginalAccess.Require(e.Items.Count == 2 && a.Items.Count == 2 && e.Items[0].Equals(labels[index]) && a.Items[0].Equals(labels[index]));
                    var count = await ReUnicodeOriginalComparison.Rows(
                        runtime,
                        actor,
                        route,
                        labels[index],
                        e.Items[1],
                        a.Items[1],
                        receipts,
                        failures
                    );
                    raw += count.Raw;
                    own += count.OwnReference;
                    authenticated += count.Authenticated;
                }
            }
        }
        bool actorClosed = false, runtimeClosed = false;
        try
        {
            await actor.DisposeAsync();
            actorClosed = true;
        }
        catch (Exception error)
        {
            failures.Add(new { ActorCleanup = error.ToString() });
        }
        try
        {
            await runtime.DisposeAsync().AsTask().WaitAsync(ReUnicodeOriginalNames.Deadline);
            runtimeClosed = true;
        }
        catch (Exception error)
        {
            failures.Add(new { RuntimeCleanup = error.ToString() });
        }
        bool passed = failures.Count == 0 && receipts.Count == ReUnicodeOriginalNames.Rows && raw == ReUnicodeOriginalNames.RawRows && own == ReUnicodeOriginalNames.ReferenceRows && authenticated == own && actorClosed && runtimeClosed;
        File.WriteAllText(
            Path.Combine(output, ReUnicodeOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Passed = passed,
                Examined = receipts.Count,
                RawRows = raw,
                OwnReferenceRows = own,
                AuthenticatedSameResourcePatterns = authenticated,
                ActorClosed = actorClosed,
                RuntimeClosed = runtimeClosed,
                FrameFieldsProjected = false,
                ApiCompatibilityPromotion = false,
                RuntimeSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(ProcessRuntime).Assembly.Location))),
                SourceImageSha256 = Convert.ToHexString(SHA256.HashData(ReUnicodeOriginalAccess.Read(ReUnicodeOriginalNames.WorkerImage))),
                SourceTextSha256 = Convert.ToHexString(SHA256.HashData(ReUnicodeOriginalAccess.Read(ReUnicodeOriginalNames.WorkerSource))),
                OriginalValuesSha256 = Convert.ToHexString(SHA256.HashData(ReUnicodeOriginalAccess.Read(ReUnicodeOriginalNames.Values))),
                OriginalStacksSha256 = Convert.ToHexString(SHA256.HashData(ReUnicodeOriginalAccess.Read(ReUnicodeOriginalNames.StackValues))),
                Comparisons = receipts,
                Failures = failures
            })
        );
        ReUnicodeOriginalAccess.Require(passed);
    }

    private static async Task<Term?> Capture(
        ProcessRuntime runtime,
        RuntimeNodeFoundationHostActor actor,
        string route,
        string file,
        string output,
        List<object> failures
    )
    {
        try
        {
            Term result = await actor.InvokeAsync(async context => await runtime.Modules.Call(context, ReUnicodeOriginalNames.Worker, route))
                .WaitAsync(ReUnicodeOriginalNames.Deadline);
            File.WriteAllBytes(Path.Combine(output, ReUnicodeOriginalNames.ActualPrefix + file), ExternalTermFormat.Encode(result));
            File.WriteAllText(
                Path.Combine(output, ReUnicodeOriginalNames.ActualPrefix + file + ReUnicodeOriginalNames.JsonSuffix),
                JsonSerializer.Serialize(IoPrintableOriginalTerms.Typed(result))
            );

            return result;
        }
        catch (Exception error)
        {
            failures.Add(new { Route = route, Failure = error.ToString(), CompleteReason = error is ErlangException e ? IoPrintableOriginalTerms.Typed(e.Reason) : null, CompleteTrace = error is ErlangException s ? IoPrintableOriginalTerms.Typed(s.StackTraceTerm) : null });

            return null;
        }
    }
}
