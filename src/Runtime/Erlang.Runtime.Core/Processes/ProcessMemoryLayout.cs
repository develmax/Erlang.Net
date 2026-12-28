namespace Erlang;

// OTP-29.2.1, erts_process_memory (erl_process_dump.c) and erl_monitor_link.c.
// Units are Eterm words in the Windows x64 reference profile. These describe
// the guest ABI. They must never replace real allocation limits or RSS.
internal static class ProcessMemoryLayout
{
    internal const int HeaderWords = 95;
    internal const int ReservedHeapWords = 4;
    internal const int MinorShrinkThreshold = 3000;
    internal const int LargeHeapThreshold = 8000;
    internal const int LinkWords = 6;
    internal const int LocalMonitorShare = 9;
    internal const int NamedMonitorShare = 10;
    internal const int AliasWords = 14;
    internal const int MessageWords = 11;
    internal const int SpecificDataWords = 14;
    internal const int SavedCallHeaderWords = 2;
    internal const int DictionaryHeaderWords = 3;
    internal const int DictionaryPairWords = 3;
    internal const int DictionaryListWords = 2;
    internal const int JitFragmentDisplacementBytes = 3;
    internal const int MessagesPerReduction = 4;
}
