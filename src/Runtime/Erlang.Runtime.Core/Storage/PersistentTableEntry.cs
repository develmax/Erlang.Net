namespace Erlang;

// A temporary staging descriptor, never a second key/value graph or lookup table.
internal readonly record struct PersistentTableEntry(ulong Hash, PersistentPairArena Area, int Slot = -1);
