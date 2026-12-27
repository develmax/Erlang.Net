namespace Erlang.Tests;

internal static class CalendarBackendNames
{
    internal const string Managed = "runtime/calendar/managed-original-terms-and-complete-stacks";
    internal const string Beam = "runtime/calendar/beam-original-terms-and-complete-stacks";
    internal const string ManagedOnly = "runtime/calendar/managed-only-without-beam-input";
    internal const string ClockRule = "runtime/calendar/utc-and-local-bif-rule-across-equivalent-years";
    internal static readonly (int First, int Second)[] EquivalentYears = [(2003, 2025), (2013, 2030)];
    internal static readonly (int Month, int Day)[] Samples = [(1, 15), (7, 1)];
    internal const string Refusals = "runtime/calendar/explicit-dependencies-and-no-fallback";
    internal const string Module = "calendar";
    internal const string Worker = "worker";
    internal const string Probe = "calendar_contract_probe";
    internal const string Image = "Erlang.Tests.Calendar.Original.beam";
    internal const string Rows = "calendar_contract.etf";
    internal const string ProbeImage = "calendar_contract_probe.beam";
    internal const string ImageHash = "B80A6102A70ED3C8F29A988FF4E1C8C8F6CA48B5B2A61C5BDB56C069ED68FE5E";
    internal const string RowsHash = "4557F0C897636E06CE4CAC164A693FC110292A781EF4B78F0167CF24EDDE8B4B";
    internal const string ProbeHash = "6589C7DF3CC3235774539145C239745345BBF328D0143380CB5C06224CD1F690";
    internal const int RowCount = 564;
    internal const int ErrorCount = 191;
    internal const int Exports = 36;
    internal const int Batch = 24;
    internal const string ModuleInfo = "module_info";
    internal const string Local = "local_time";
    internal const string Universal = "universal_time";
    internal const string Week = "iso_week_number";
    internal const string Parse = "rfc3339_to_system_time";
    internal const string Format = "system_time_to_rfc3339";
    internal const string TimeUnit = "unit";
    internal const string Offset = "offset";
    internal const string BeforeEpoch = "1969-12-31T23:59:59.999Z";
    internal const string Utc = "Z";
    internal static readonly string[] Dependencies = ["erlang", "lists", "proplists"];
}
