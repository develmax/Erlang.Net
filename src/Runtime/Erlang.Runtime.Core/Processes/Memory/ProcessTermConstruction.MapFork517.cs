namespace Erlang;

internal sealed partial class ProcessTermConstruction
{
    private readonly List<Term>? forkAdds517;
    private bool forkCommitted517;
    internal ProcessTermFrame Frame517 => frame;

    private ProcessTermConstruction(ProcessTermFrame frame, ProcessTermConstruction parent)
    {
        this.frame = frame;
        magicOwner576 = parent.magicOwner576 ?? parent;
        admitted = parent.admitted;
        forkAdds517 = new();
    }

    internal ProcessTermConstruction Fork517(ProcessTermFrame target) => new(target, this);

    internal void CommitFork517() => forkCommitted517 = true;

    internal void RollbackFork517()
    {
        if (!forkCommitted517 && forkAdds517 is not null)
            foreach (Term value in forkAdds517)
                admitted.Remove(value);
    }
}
