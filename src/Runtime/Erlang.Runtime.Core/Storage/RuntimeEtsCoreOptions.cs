namespace Erlang;

internal sealed record RuntimeEtsCoreOptions(
    EtsCoreTableKind Kind,
    RuntimeEtsProtection Protection,
    bool Named,
    long KeyPosition
)
{
    // Requested logical hints; the shared gate/leases retain actual storage safety.
    // These properties do not assert a physical native lock count or implement info/2.
    internal bool RequestedReadConcurrency { get; init; }
    internal EtsWriteConcurrency RequestedWriteConcurrency { get; init; }
    internal int RequestedFixedWriteLocks { get; init; }
    internal bool Compressed { get; init; }
    internal bool? RequestedDecentralizedCounters { get; init; }

    internal static RuntimeEtsCoreOptions Parse(Term options, CancellationToken cancellation)
    {
        var kind = EtsCoreTableKind.Set;
        var protection = RuntimeEtsProtection.Protected;
        bool named = false;
        bool compressed = false;
        long keyPosition = 1;
        bool readConcurrency = false;
        var writeConcurrency = EtsWriteConcurrency.Disabled;
        int fixedWriteLocks = 0;
        bool? decentralizedCounters = null;
        Term rest = options;
        while (rest is Cons cell)
        {
            cancellation.ThrowIfCancellationRequested();
            switch (cell.Head)
            {
                case Atom { Name: RuntimeEtsCoreNames.Set or RuntimeEtsCoreNames.Protected }: break; // source NO-OP, not resets
                case Atom { Name: RuntimeEtsCoreNames.OrderedSet }: kind = EtsCoreTableKind.OrderedSet; break;
                case Atom { Name: RuntimeEtsCoreNames.Bag }: kind = EtsCoreTableKind.Bag; break;
                case Atom { Name: RuntimeEtsCoreNames.DuplicateBag }: kind = EtsCoreTableKind.DuplicateBag; break;
                case Atom { Name: RuntimeEtsCoreNames.Public }: protection = RuntimeEtsProtection.Public; break;
                case Atom { Name: RuntimeEtsCoreNames.Private }: protection = RuntimeEtsProtection.Private; break;
                case Atom { Name: RuntimeEtsCoreNames.Named }: named = true; break;
                case TupleTerm { Items.Count: 2 } pair when pair.Items[0] is Atom { Name: RuntimeEtsCoreNames.KeyPosition }
                    && pair.Items[1] is Integer number && number.Value > 0 && number.Value <= RuntimeEtsCoreNames.MaximumSmall64:
                    keyPosition = (long)number.Value; break;
                case TupleTerm { Items.Count: 2 } pair when pair.Items[0] is Atom { Name: RuntimeEtsCoreNames.Heir }
                    && pair.Items[1] is Atom { Name: RuntimeEtsCoreNames.None }:
                    break;
                case TupleTerm { Items.Count: 2 } pair when pair.Items[0] is Atom { Name: RuntimeEtsCoreNames.ReadConcurrency }:
                    readConcurrency = pair.Items[1] switch
                    {
                        Atom { Name: ErlangBooleanAtoms.True } => true,
                        Atom { Name: ErlangBooleanAtoms.False } => false,
                        _ => throw new RuntimeEtsCoreFailure(RuntimeEtsCoreCause.None)
                    };
                    break;
                case TupleTerm { Items.Count: 2 } pair when pair.Items[0] is Atom { Name: RuntimeEtsCoreNames.WriteConcurrency }:
                    fixedWriteLocks = 0;
                    writeConcurrency = pair.Items[1] switch
                    {
                        Atom { Name: ErlangBooleanAtoms.True } => EtsWriteConcurrency.Enabled,
                        Atom { Name: ErlangBooleanAtoms.False } => EtsWriteConcurrency.Disabled,
                        Atom { Name: EtsConcurrencyNames.Auto } => EtsWriteConcurrency.Automatic,
                        TupleTerm { Items.Count: 2 } fixedLocks
                            when fixedLocks.Items[0] is Atom { Name: EtsConcurrencyNames.FixedHashLocks }
                                && fixedLocks.Items[1] is Integer count
                                && count.Value >= EtsConcurrencyNames.MinimumFixedLocks
                                && count.Value <= EtsConcurrencyNames.MaximumFixedLocks
                            => EtsWriteConcurrency.FixedHashLocks,
                        _ => throw new RuntimeEtsCoreFailure(RuntimeEtsCoreCause.None)
                    };
                    if (writeConcurrency == EtsWriteConcurrency.FixedHashLocks)
                        fixedWriteLocks = (int)((Integer)((TupleTerm)pair.Items[1]).Items[1]).Value;
                    break;
                case TupleTerm { Items.Count: 2 } pair when pair.Items[0] is Atom { Name: RuntimeEtsCoreNames.Counters }:
                    decentralizedCounters = pair.Items[1] switch
                    {
                        Atom { Name: ErlangBooleanAtoms.True } => true,
                        Atom { Name: ErlangBooleanAtoms.False } => false,
                        _ => throw new RuntimeEtsCoreFailure(RuntimeEtsCoreCause.None)
                    };
                    break;
                case Atom { Name: RuntimeEtsCoreNames.Compressed }:
                    compressed = true;
                    break;
                case TupleTerm pair when pair.Items.Count > 0 && pair.Items[0] is Atom
                {
                    Name:
                    RuntimeEtsCoreNames.Heir
                }:
                    throw new NotSupportedException(RuntimeEtsCoreNames.UnsupportedPolicy);
                default: throw new RuntimeEtsCoreFailure(RuntimeEtsCoreCause.None);
            }
            rest = cell.Tail;
        }
        if (rest is not Nil) throw new RuntimeEtsCoreFailure(RuntimeEtsCoreCause.None);
        cancellation.ThrowIfCancellationRequested();
        if (kind == EtsCoreTableKind.OrderedSet && writeConcurrency == EtsWriteConcurrency.FixedHashLocks)
            throw new RuntimeEtsCoreFailure(RuntimeEtsCoreCause.None);

        return new RuntimeEtsCoreOptions(
            kind,
            protection,
            named,
            keyPosition
        )
        {
            Compressed = compressed,
            RequestedReadConcurrency = readConcurrency,
            RequestedWriteConcurrency = writeConcurrency,
            RequestedFixedWriteLocks = fixedWriteLocks,
            RequestedDecentralizedCounters = decentralizedCounters
        };
    }
}
