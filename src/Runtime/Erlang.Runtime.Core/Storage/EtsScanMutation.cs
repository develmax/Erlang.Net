namespace Erlang;

// The callback stages results against the observed slot identity. All
// backing leases have been released and no changes are visible to readers.
// Each writer rechecks generation and payload before its atomic publication.
internal sealed record EtsScanMutation(
    bool Replacing,
    Action<RuntimeEtsObjectSlot, Term> Stage
);
