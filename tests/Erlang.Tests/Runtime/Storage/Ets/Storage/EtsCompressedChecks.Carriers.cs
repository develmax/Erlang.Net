using System.Collections;
using static Erlang.Term;
using static Erlang.Tests.AllocatorControlTestNames;

namespace Erlang.Tests;

internal static partial class EtsCompressedChecks
{
    internal static async Task VerifyCarriers()
    {
        await using var runtime = new ProcessRuntime(new ProcessRuntimeOptions { ManagedOnly = true });
        Install(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        object storage = EtsFoundationAccess.Get(runtime);
        await actor.InvokeAsync(async context =>
        {
            async Task SetLimit(long limit, string response)
            {
                Term result = await runtime.Modules.Call(
                    context,
                    ErlangModuleNames.Module,
                    SequenceTraceNames.SystemFlag,
                    A(RuntimeSystemFlagNames.Allocator),
                    Tuple(A(AllocatorBackendNames.Ets), A(AllocatorBackendNames.SingleBlockThreshold), I(limit))
                );
                Require(result.Equals(A(response)));
            }

            async Task<(Term Table, Array Carrier, long Size)> Insert(bool compressed, bool shared)
            {
                Term options = compressed
                    ? List(A(EtsCompressedTestNames.Compressed))
                    : Nil.Value;
                Term table = await Call(
                    runtime,
                    context,
                    EtsCompressedTestNames.New,
                    A(EtsCompressedTestNames.Name),
                    options
                );
                var bytes = new byte[SampleLength];
                new Random(SampleLength).NextBytes(bytes);
                Term data = Tuple(new BitString(bytes), Cons.From(Enumerable.Range(0, SampleTerms).Select(n => I(n))));
                Term[] rows = [Tuple(I(1), data), Tuple(I(2), data)];
                await Call(
                    runtime,
                    context,
                    EtsCompressedTestNames.Insert,
                    table,
                    List(rows)
                );
                object owner = EtsFoundationAccess.Invoke(storage, EtsCompressedTestNames.Resolve, table)!;
                object[] payloads = ((IEnumerable)Property(owner, EtsCompressedTestNames.Rows)).Cast<object>()
                    .Select(slot => Field(Property(slot, EtsCompressedTestNames.PayloadProperty), EtsCompressedTestNames.PayloadField)!)
                    .ToArray();
                Require(payloads.Length == 2);

                Array Carrier(object payload) => compressed
                    ? (byte[])Property(Field(payload, EtsCompressedTestNames.CompressedField)!, EtsCompressedTestNames.Encoded)
                    : (Array)Field(payload, EtsCompressedTestNames.NodesField)!;
                Array first = Carrier(payloads[0]);
                Array second = Carrier(payloads[1]);
                long size = (long)Property(payloads[0], CarrierBytes);
                Require(size >= MinimumThreshold && size < TuningRequest);
                Require(ReferenceEquals(first, second) == shared);
                long maximum = Math.Max(size, (long)Property(payloads[1], CarrierBytes));

                for (int i = 0; i < rows.Length; i++)
                {
                    Term found = await Call(
                        runtime,
                        context,
                        EtsCompressedTestNames.Lookup,
                        table,
                        I(i + 1)
                    );
                    Require(found.Equals(List(rows[i])));
                    if (i == 0)
                        await Call(
                            runtime,
                            context,
                            EtsCompressedTestNames.Delete,
                            table,
                            I(1)
                        );
                }

                return (table, second, maximum);
            }

            foreach (bool compressed in new[] { false, true })
            {
                await SetLimit(TuningRequest, Accepted);
                var previous = await Insert(compressed, true);
                await SetLimit(MinimumThreshold, Accepted);
                await SetLimit(UpperUnsupportedThreshold, SystemAllocatorQueryNames.NotSupported);
                var low = await Insert(compressed, false);
                await SetLimit(low.Size, Accepted);
                var exact = await Insert(compressed, false);
                await SetLimit(low.Size + 1, Accepted);
                var above = await Insert(compressed, true);
                Require(!ReferenceEquals(previous.Carrier, above.Carrier));
                foreach (var item in new[] { previous, low, exact, above })
                {
                    Term value = await Call(
                        runtime,
                        context,
                        EtsCompressedTestNames.Lookup,
                        item.Table,
                        I(2)
                    );
                    Require(value is Cons { Tail: Nil });
                    await Call(
                        runtime,
                        context,
                        EtsCompressedTestNames.Delete,
                        item.Table
                    );
                }
            }

            return true;
        });
        runtime.AssertManagedOnly();
    }
}
