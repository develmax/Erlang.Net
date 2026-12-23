namespace Erlang;

// Owns both the candidate register snapshot and metadata until interpreter
// admission. Rejected, cancelled and post-return selections must be disposed.
internal sealed class BeamReceiveSelection : IGuestMailboxSelection
{
    private BeamRegisterState? registers;
    private IDisposable? metadata;
    private ProcessTermFrame? mailboxCandidate;

    public void AttachMailboxCandidate(ProcessTermFrame candidate)
    {
        if (mailboxCandidate is not null)
            throw new InvalidOperationException(MailboxCustodyNames.DuplicateReceiveCandidate);
        mailboxCandidate = candidate;
    }

    internal BeamReceiveSelection(
        int nextInstructionIndex,
        BeamRegisterState registers,
        IReadOnlyList<Term> clearMarkers
    )
    {
        NextInstructionIndex = nextInstructionIndex;
        ClearMarkers = clearMarkers;
        // The producer retains register ownership if publication throws.
        metadata = registers.ProtectRoots(clearMarkers.ToArray());
        this.registers = registers;
    }

    internal int NextInstructionIndex { get; }
    internal IReadOnlyList<Term> ClearMarkers { get; }

    internal BeamRegisterState TakeRegisters()
    {
        BeamRegisterState result = registers
            ?? throw new ObjectDisposedException(nameof(BeamReceiveSelection));
        registers = null;

        return result;
    }

    public void Dispose()
    {
        BeamRegisterState? captured = registers;
        registers = null;
        IDisposable? capturedMetadata = metadata;
        metadata = null;
        ProcessTermFrame? capturedCandidate = mailboxCandidate;
        mailboxCandidate = null;
        MailboxReceiveCleanup.Dispose(
            captured,
            capturedMetadata,
            capturedCandidate,
            null
        );
    }
}
