using System.Reflection;

namespace Erlang.Tests;

internal static class QueueCustodyNames
{
    internal const string Test = "runtime/queue/core/shared-payload-and-tails-after-collection";
    internal const string DiscoveryTest = "runtime/known-nodes/immutable-local-name-discovery";
    internal const string Failure = "Queue custody or incoming name discovery changed.";
    internal const string Module = "queue_custody";
    internal const string Function = "run";
    internal const string Source = "Erlang.Tests.Resources.Beam.queue_custody.erl";
    internal const string Image = "Erlang.Tests.Resources.Beam.queue_custody.beam";
    internal const string Debug = "erts_debug";
    internal const string Queue = "queue";
    internal const string Erlang = "erlang";
    internal const string Heap = "TermHeap506";
    internal const string Enter = "Enter";
    internal const string Reserve = "Reserve";
    internal const string CreateCons = "CreateConsInto507";
    internal const string CreateTuple = "CreateTupleInto507";
    internal const string Storage = "OwnedStorage506";
    internal const string KnownNodes = "KnownNodes";
    internal const string CanSkip = "CanSkipNameDiscovery";
    internal const string Collect = "Collect";
    internal const string Observe = "ObserveIncomingTerm";
    internal const string AtomName = "queue_observer_atom";
    internal const BindingFlags Members = BindingFlags.Public | BindingFlags.Instance | BindingFlags.NonPublic;
}
