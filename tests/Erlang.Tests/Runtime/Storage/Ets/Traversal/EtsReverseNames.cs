namespace Erlang.Tests;

internal static class EtsReverseNames
{
    internal const string Prefix = "runtime/ets-reverse-slice/";
    internal const string Module = "ets_reverse_slice";
    internal const string Source = ".ets_reverse_slice.erl";
    internal const string Image = ".ets_reverse_slice.beam";
    internal const string Lists = "lists";
    internal const string SourceDigest = "B7CD27221E43BADCA51AD9BE4A7620A0E477A88099D15F4EABA0EE72BE6D904E";
    internal const string ImageDigest = "68B2B09EB3248C1A1F9468C577FCA56F22C4EB48A1E9C493730482C116562F9D";

    // The single-operation guest used to stall after matching eight items.
    // Keep the same 8-second outer limit and the worker's own 5-second bound.
    internal static readonly TimeSpan Deadline = TimeSpan.FromSeconds(8);

    internal static readonly (string Profile, string Digest)[] Profiles =
    [
        ("single", "71041EB0653676181A07DF07C8977EC923F18E7E31387333F0D8C082AA393ADE"),
        ("short", "6CC13C138ECCCDFFADEFF001ED94E43C3B96332ED68E1F7BDA82BF2074FB27F8"),
        ("error", "4804FDA5E5D1EBF3B516863850A6FE8D121834AAB73B5AD1D2A085910EEDF67D"),
        ("edge", "23478702069906D75A0F95C053C64E34407726216B7DDC6B95531F1565B1A739"),
        ("budget", "3540F9F81588B4AB88D776AD90F41E9F7D0C76D2E43756A14391F32B35920E8C")
    ];
}
