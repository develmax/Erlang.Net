using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class ProcessRetirementChecks
{
    internal static async Task Run()
    {
        byte[] manifest = Resource(ProcessRetirementNames.Manifest);
        if (Convert.ToHexString(SHA256.HashData(manifest)) != ProcessRetirementNames.ManifestSha256)
            throw new InvalidDataException(ProcessLivenessReferenceNames.Failure);
        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(manifest)!;

        Term Row(Term value) => Term.List(Term.Tuple(Term.A(ProcessRetirementNames.Case), Term.Tuple(Term.A(ProcessRetirementNames.Success), value)));
        Term values = Row(await RunScenario(null));
        var profiles = new List<Term>();
        foreach (int? depth in ProcessRetirementNames.Depths)
            profiles.Add(Term.Tuple(depth is int n ? Term.I(n) : Term.A(ProcessRetirementNames.Default), Row(await RunScenario(depth))));
        foreach (var pair in new[] { (ProcessRetirementNames.Values, values), (ProcessRetirementNames.Stacks, Cons.From(profiles)) })
        {
            byte[] expected = Resource(pair.Item1);
            if (Convert.ToHexString(SHA256.HashData(expected)) != hashes[pair.Item1] || !ExternalTermFormat.Encode(pair.Item2).AsSpan().SequenceEqual(expected))
                throw new InvalidDataException(ProcessLivenessReferenceNames.Failure);
        }
    }

    private static byte[] Resource(string name)
    {
        using Stream input = typeof(ProcessRetirementChecks).Assembly.GetManifestResourceStream(ProcessRetirementNames.Prefix + name)
            ?? throw new InvalidDataException(ProcessLivenessReferenceNames.Failure);
        using var output = new MemoryStream();
        input.CopyTo(output);

        return output.ToArray();
    }

    private static async Task<Term> RunScenario(int? depth)
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(registry =>
        {
            RuntimeBootstrapProcessAlive425.Register(runtime, registry);
            RuntimeBootstrapDirtyQuery423.Register(runtime, registry);
        });
        await using var observer = new RuntimeNodeFoundationHostActor(runtime);
        await using var target = new RuntimeNodeFoundationHostActor(runtime);
        ProcessContext child = await target.Ready;
        if (depth is int backtraceDepth)
            await observer.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                ProcessLivenessReferenceNames.Erlang,
                ProcessRetirementNames.SystemFlag,
                Term.A(ProcessRetirementNames.BacktraceDepth),
                Term.I(backtraceDepth)
            ));
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        int finished = 0;
        Task<bool> work = target.InvokeAsync(async context =>
        {
            runtime.Register(ProcessRetirementNames.Registered, context.Self);
            await DirtyNativeAccess.Schedule(
                context,
                DirtyNativeTestNames.Cpu,
                [],
                (_, _) =>
                {
                    entered.Set();
                    if (!release.Wait(ProcessLivenessReferenceNames.Deadline))
                        throw new InvalidOperationException(ProcessLivenessReferenceNames.Failure);

                    Volatile.Write(ref finished, 1);

                    return Nil.Value;
                }
            );

            return true;
        });
        Task<Term>? query = null;
        Term? internalReply = null;
        bool physical;
        try
        {
            if (!entered.Wait(ProcessLivenessReferenceNames.Deadline))
                throw new InvalidOperationException(ProcessLivenessReferenceNames.Failure);
            physical = DirtyNativeAccess.Field<int>(DirtyNativeAccess.Snapshot(runtime), DirtyNativeTestNames.Running) == 1;
            if (!physical)
                throw new InvalidOperationException(ProcessLivenessReferenceNames.Failure);
            await observer.Invoke(context =>
            {
                runtime.Exit(context, child.Self, Term.A(ProcessLivenessReferenceNames.Kill));

                return true;
            });
            if (target.Process.Completion.IsCompleted)
                throw new InvalidOperationException(ProcessLivenessReferenceNames.Failure);
            query = observer.InvokeAsync(async context =>
            {
                ReferenceTerm reference = runtime.MakeReference();
                await runtime.Modules.Call(
                    context,
                    ProcessRetirementNames.Internal,
                    ProcessLivenessReferenceNames.Alive,
                    child.Self,
                    reference
                );
                Term result = await runtime.Modules.Call(
                    context,
                    ProcessLivenessReferenceNames.Erlang,
                    ProcessLivenessReferenceNames.Alive,
                    child.Self
                );
                Term? reply = await context.Mailbox.ReceiveAsync<Term>(
                    value => value is TupleTerm pair && pair.Items[0].Equals(reference) ? value : null,
                    ProcessLivenessReferenceNames.Deadline,
                    context.Cancellation
                );
                internalReply = ((TupleTerm)reply!).Items[1];

                return result;
            });
            if (!(await query.WaitAsync(ProcessLivenessReferenceNames.Deadline)).Equals(Term.A(ErlangBooleanAtoms.False)))
                throw new InvalidOperationException(ProcessLivenessReferenceNames.Failure);
            if (!runtime.WhereIs(ProcessRetirementNames.Registered).Equals(Term.A(ProcessRegistryAtoms.Undefined)))
                throw new InvalidOperationException(ProcessLivenessReferenceNames.Failure);
            if (target.Process.Completion.IsCompleted || Volatile.Read(ref finished) != 0)
                throw new InvalidOperationException(ProcessLivenessReferenceNames.Failure);
            // This is a logical dirty-status query, not a physical worker completion marker.
            Term dirty = await observer.InvokeAsync(async context => await runtime.Modules.Call(
                context,
                ProcessRetirementNames.Internal,
                ProcessRetirementNames.DirtyQuery,
                child.Self
            ));
            Term observation = Term.Tuple(
                Term.A(physical ? ErlangBooleanAtoms.True : ErlangBooleanAtoms.False),
                await query,
                runtime.WhereIs(ProcessRetirementNames.Registered),
                dirty,
                internalReply!
            );
            release.Set();
            await target.Process.Completion.WaitAsync(ProcessLivenessReferenceNames.Deadline);
            if (Volatile.Read(ref finished) != 1)
                throw new InvalidOperationException(ProcessLivenessReferenceNames.Failure);

            return observation;
        }
        finally
        {
            release.Set();
            try
            {
                await work.WaitAsync(ProcessLivenessReferenceNames.Deadline);
            }
            catch (OperationCanceledException) { }
            if (query is not null)
                await query.WaitAsync(ProcessLivenessReferenceNames.Deadline);
        }
    }
}
