using System.Runtime.InteropServices;

namespace Erlang;

internal sealed class ErlDriverEntry
{
    private readonly nint entry;
    private readonly ErlDriverAbiLayout layout;
    private readonly Dictionary<string, nint> addresses = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Delegate?> callbacks = new(StringComparer.Ordinal);

    internal ErlDriverEntry(nint entry, ErlDriverAbiLayout layout)
    {
        this.entry = entry;
        this.layout = layout;
        // Source load_driver_entry rejects an old marker before reading the
        // version tail. Do not read beyond an obsolete entry merely to reject it.
        Marker = Integer(ErlDriverEntryNames.Marker);
        if (Marker != ErlDriverEntryNames.ExtendedMarker) return;
        Major = Integer(ErlDriverEntryNames.Major);
        Minor = Integer(ErlDriverEntryNames.Minor);
        if (!HasValidVersion) return;
        Flags = Integer(ErlDriverEntryNames.Flags);
        Name = Pointer(ErlDriverEntryNames.DriverName);
        // init_driver copies actual operation pointers before entry.init runs.
        // Subsequent guest calls use this immutable admitted function snapshot.
        Capture<ErlDriverEntryTypes.Initialize>(ErlDriverEntryNames.Init);
        Capture<ErlDriverEntryTypes.Start>(ErlDriverEntryNames.Start);
        Capture<ErlDriverEntryTypes.Stop>(ErlDriverEntryNames.Stop);
        Capture<ErlDriverEntryTypes.Output>(ErlDriverEntryNames.Output);
        Capture<ErlDriverEntryTypes.Ready>(ErlDriverEntryNames.ReadyInput);
        Capture<ErlDriverEntryTypes.Ready>(ErlDriverEntryNames.ReadyOutput);
        Capture<ErlDriverEntryTypes.Finish>(ErlDriverEntryNames.Finish);
        Capture<ErlDriverEntryTypes.Control>(ErlDriverEntryNames.Control);
        Capture<ErlDriverEntryTypes.Unary>(ErlDriverEntryNames.Timeout);
        Capture<ErlDriverEntryTypes.Binary>(ErlDriverEntryNames.OutputVector);
        Capture<ErlDriverEntryTypes.Binary>(ErlDriverEntryNames.ReadyAsync);
        Capture<ErlDriverEntryTypes.Unary>(ErlDriverEntryNames.Flush);
        Capture<ErlDriverEntryTypes.Call>(ErlDriverEntryNames.Call);
        Capture<ErlDriverEntryTypes.Binary>(ErlDriverEntryNames.ProcessExit);
        Capture<ErlDriverEntryTypes.Binary>(ErlDriverEntryNames.StopSelect);
        if (Major > ErlDriverEntryNames.EmergencyMajor
            || Major == ErlDriverEntryNames.EmergencyMajor && Minor >= ErlDriverEntryNames.EmergencyMinor)
            Capture<ErlDriverEntryTypes.Unary>(ErlDriverEntryNames.EmergencyClose);
    }

    internal nint EntryPointer => entry;
    internal int Major { get; }
    internal int Minor { get; }
    internal int Marker { get; }
    internal int Flags { get; }
    internal nint Name { get; }
    internal bool HasValidVersion => Marker == ErlDriverEntryNames.ExtendedMarker
        && Major >= ErlDriverEntryNames.MinimumMajor
        && (Major < ErlDriverEntryNames.CurrentMajor
            || Major == ErlDriverEntryNames.CurrentMajor && Minor <= ErlDriverEntryNames.CurrentMinor);

    private int Integer(string field) => Marshal.ReadInt32(entry, layout.EntryOffset(field, sizeof(int)));

    private nint Pointer(string field) => Marshal.ReadIntPtr(entry, layout.EntryOffset(field, IntPtr.Size));

    private void Capture<T>(string field) where T : Delegate
    {
        nint function = Pointer(field);
        addresses.Add(field, function);
        callbacks.Add(field, function == nint.Zero ? null : Marshal.GetDelegateForFunctionPointer<T>(function));
    }

    internal nint Address(string field) => addresses.TryGetValue(field, out var pointer) ? pointer : nint.Zero;

    internal T? Callback<T>(string field) where T : Delegate
        => callbacks.TryGetValue(field, out var value) ? (T?)value : null;

    internal unsafe bool NameEquals(ReadOnlySpan<byte> expected)
    {
        byte* name = (byte*)Name;
        if (name == null) return false;
        for (int index = 0; index < expected.Length; index++)
            if (name[index] == 0 || name[index] != expected[index]) return false;

        return name[expected.Length] == 0;
    }
}
