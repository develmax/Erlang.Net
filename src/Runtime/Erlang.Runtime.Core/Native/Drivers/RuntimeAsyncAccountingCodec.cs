using System.Numerics;
using System.Text.Json;

namespace Erlang;

internal static class RuntimeAsyncAccountingCodec
{
    internal static string Action(RuntimeMicrostateAction action) => action switch
    {
        RuntimeMicrostateAction.Enable => ErlDriverAsyncAccountingWireNames.Enable,
        RuntimeMicrostateAction.Disable => ErlDriverAsyncAccountingWireNames.Disable,
        RuntimeMicrostateAction.Reset => ErlDriverAsyncAccountingWireNames.Reset,
        RuntimeMicrostateAction.Gather => ErlDriverAsyncAccountingWireNames.Gather,
        _ => throw new ArgumentOutOfRangeException(nameof(action))
    };

    internal static T Decode<T>(byte[] bytes)
    {
        using var document = JsonDocument.Parse(bytes);
        if (document.RootElement.ValueKind != JsonValueKind.Object) throw Invalid();
        UniqueProperties(document.RootElement);

        return ErlDriverPrimitiveWire.Decode<T>(bytes);
    }

    private static void UniqueProperties(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in value.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw Invalid();
                UniqueProperties(property.Value);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (var item in value.EnumerateArray()) UniqueProperties(item);
    }

    internal static InvalidDataException Invalid() => new(DriverParentWireNames.Invalid);

    internal static void Capture(ErlDriverAsyncAccountingCaptureReply value, ulong epoch, int expected)
    {
        if (value.Version != ErlDriverAsyncAccountingWireNames.Version
            || value.Profile != ErlDriverAsyncAccountingWireNames.Profile || value.Epoch != epoch
            || value.Token == 0 || value.Generation is null
            || !Guid.TryParseExact(value.Generation, "N", out var generation)
            || generation.ToString("N") != value.Generation || expected < 0
            || expected > RuntimeDriverFrontendOptionNames.MaximumAsyncThreads || value.Count != (uint)expected
            || value.Frequency != ErlDriverAsyncAccountingNames.PublicFrequency
            || (value.Count == 0 ? value.RawQpcFrequency != 0
                : value.RawQpcFrequency == 0 || value.RawQpcFrequency > uint.MaxValue))
            throw Invalid();
    }

    private static void Echo(
        int version,
        string profile,
        ulong epoch,
        string generation,
        ulong token,
        ErlDriverAsyncAccountingCaptureReply captured
    )
    {
        if (version != captured.Version || profile != captured.Profile || epoch != captured.Epoch
            || generation != captured.Generation || token != captured.Token) throw Invalid();
    }

    internal static void Ack(ErlDriverAsyncAccountingAck value,
        ErlDriverAsyncAccountingCaptureReply captured, string phase)
    {
        Echo(
            value.Version,
            value.Profile,
            value.Epoch,
            value.Generation,
            value.Token,
            captured
        );
        if (value.Phase != phase) throw Invalid();
    }

    internal static RuntimeMicrostateSnapshot[] Rows(ErlDriverAsyncAccountingApplyReply value,
        ErlDriverAsyncAccountingCaptureReply captured, string action)
    {
        Echo(
            value.Version,
            value.Profile,
            value.Epoch,
            value.Generation,
            value.Token,
            captured
        );
        if (value.Action != action || value.Rows is null
            || value.Rows.Length != (action == ErlDriverAsyncAccountingWireNames.Gather ? captured.Count : 0))
            throw Invalid();
        var snapshots = new RuntimeMicrostateSnapshot[value.Rows.Length];
        var physicalThreads = new HashSet<uint>();
        for (int index = 0; index < value.Rows.Length; index++)
        {
            var row = value.Rows[index];
            if (row is null || row.Identity != (uint)index || row.OperatingSystemThread == 0
                || !physicalThreads.Add(row.OperatingSystemThread)
                || row.State >= ErlDriverAsyncAccountingNames.States || row.Frequency != captured.Frequency
                || row.Counters is null || row.Counters.Length != ErlDriverAsyncAccountingNames.States)
                throw Invalid();
            var counters = new BigInteger[ErlDriverAsyncAccountingNames.States];
            for (int state = 0; state < counters.Length; state++)
                counters[state] = new BigInteger(unchecked((long)row.Counters[state]));
            snapshots[index] = new(RuntimeMicrostateNames.Async, index, counters);
        }

        return snapshots;
    }

    internal static void RequireFrameBudget(int count, int maximum)
    {
        if (count < 0 || count > RuntimeDriverFrontendOptionNames.MaximumAsyncThreads) throw Invalid();
        // Conservative byte-size model only, never emitted/registered sample rows.
        // Include outer byte[] Base64 expansion and all maximum-width raw words.
        long inner = checked(RuntimeAsyncAccountingNames.InnerHeaderBound
            + count * RuntimeAsyncAccountingNames.InnerRowBound);
        long total = checked(RuntimeAsyncAccountingNames.OuterHeaderBound + ((inner + 2) / 3) * 4);
        if (total > maximum) throw new NotSupportedException(RuntimeAsyncAccountingNames.Unsupported);
    }
}
