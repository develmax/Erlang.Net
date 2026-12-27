namespace Erlang;

internal sealed class MailboxSelectionAdmission
{
    private readonly ProcessContext context;
    private readonly ProcessTermFrame? anchor;
    private object? protocolMatcher601;
    private OwnedTermInvocation? sourceOwner;
    private object? sourceMatcher;

    private MailboxSelectionAdmission(ProcessContext context, ProcessTermFrame? anchor)
    {
        this.context = context;
        this.anchor = anchor;
    }

    internal static MailboxSelectionAdmission? Source(ProcessContext context, object matcher)
    {
        OwnedTermInvocation? active = context.CurrentOwned506;
        if (!context.Runtime.MessageSnapshotRouteReady593 || !context.OwnedExecutionEnabled683 || active is not { CanBorrow507: true, IsDisposed: false }
            || active.BindingKind507 is not (OwnedBindingKind.CompilerGuest or OwnedBindingKind.PreparedGuest)
            || active.SourceEvaluationDepth511 == 0 || !active.OwnsContext507(context)
            || !RuntimeActorExecutionTurn.IsOwnedBy(context))
            return null;

        return new(context, active.Frame) { sourceOwner = active, sourceMatcher = matcher };
    }

    internal static MailboxSelectionAdmission ProcessInfoReply601<T>(
        ProcessContext context, IProcessInfoMailboxSelector<T> matcher) where T : class
    {
        if (!ReferenceEquals(matcher.Context, context))
            throw new InvalidOperationException(MailboxSnapshotNames.InvalidAdmission);

        return new(context, null) { protocolMatcher601 = matcher };
    }

    internal ValueTask<T?> InvokeProcessInfo601<T>(IProcessInfoMailboxSelector<T> matcher, Term value) where T : class
    {
        if (!ReferenceEquals(protocolMatcher601, matcher) || !ReferenceEquals(matcher.Context, context))
            throw new InvalidOperationException(MailboxSnapshotNames.InvalidAdmission);

        return matcher.Select(value);
    }

    // Called only by the actual private BeamOwnedRoots instance holding its
    // registered frame. Public/opaque selectors never obtain this capability.
    internal static MailboxSelectionAdmission? Beam(ProcessContext context, ProcessTermFrame frame)
    {
        if (!context.Runtime.MessageSnapshotRouteReady593 || !context.OwnedExecutionEnabled683)
            return null;

        if (!RuntimeActorExecutionTurn.IsOwnedBy(context))
            throw new InvalidOperationException(MailboxCustodyNames.InvalidReceiveAdmission);

        using var validation = context.TermHeap506.Borrow(frame, Nil.Value);

        return new(context, frame);
    }

    internal ValueTask<T?> InvokeSource<T>(ISourceMailboxSelector<T> matcher, Term candidate) where T : class
    {
        if (!ReferenceEquals(matcher, sourceMatcher) || !ReferenceEquals(matcher.Context, context))
            throw new InvalidOperationException(MailboxCustodyNames.InvalidReceiveAdmission);

        return matcher.Select(candidate);
    }

    internal ProcessExecutionAwaitable ResumeExecution()
        => protocolMatcher601 is null ? context.ResumeExecution()
            : new(ValueTask.CompletedTask, null, ProcessExecutionAdmission.Continuation);

    internal bool IsBeam => anchor is not null && sourceOwner is null && protocolMatcher601 is null;

    internal ValueTask ChargeBeamSkip()
        => IsBeam && context.InBeamExecution
            ? context.ChargeAsync(context.Mailbox.SkipBeamMessage())
            : ValueTask.CompletedTask;

    internal MailboxGuestCandidate Prepare(Term value, MailboxGraphSnapshot? graph601 = null)
    {
        if (protocolMatcher601 is not null)
            return new MailboxGuestCandidate(value, graph601);
        ObjectDisposedException.ThrowIf(anchor is null || anchor.IsDisposed, anchor);
        if (sourceOwner is not null && (!ReferenceEquals(context.CurrentOwned506, sourceOwner)
            || sourceOwner.IsDisposed || !sourceOwner.CanBorrow507 || !sourceOwner.OwnsContext507(context)))
            throw new InvalidOperationException(MailboxCustodyNames.InvalidReceiveAdmission);
        if (!RuntimeActorExecutionTurn.IsOwnedBy(context))
            throw new InvalidOperationException(MailboxCustodyNames.InvalidReceiveAdmission);

        return new(context, value, graph601);
    }
}
