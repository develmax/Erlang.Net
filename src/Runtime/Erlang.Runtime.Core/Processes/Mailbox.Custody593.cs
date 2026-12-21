using System.Runtime.ExceptionServices;

namespace Erlang;

public sealed partial class Mailbox
{
    private bool closed593;
    internal ProcessRuntime? Runtime593 { get; init; }
    internal MailboxRetirementTracker PayloadRetirements593 { get; } = new();

    private MailboxEntryCustody? PrepareCustody593(MailboxPublicationScope? publication)
    {
        if (publication is null || Volatile.Read(ref closed593))
            return null;

        if (!ReferenceEquals(Runtime593, publication.Runtime))
            throw new NotSupportedException(ProcessTermNames.ForeignRoot);

        MailboxForkResult prepared = publication.Runtime.MailboxRoots593.ForkForPublication(publication, PayloadRetirements593);
        if (prepared.Failure is not null)
        {
            // A target that closed during admission remains a dropped send;
            // the publication scope still owns rejected-work cleanup outside R.
            if (prepared.Failure is ObjectDisposedException && Volatile.Read(ref closed593))
                return null;

            ExceptionDispatchInfo.Capture(prepared.Failure).Throw();
        }

        return prepared.Admitted is { } work ? new MailboxEntryCustody(work) : null;
    }

    // Preserve both original reflection-visible helper signatures.
    private Term OpaqueCandidate593(Term value) => OpaqueCandidateWithCustody292(value, null, null);

    private Term OpaqueCandidate593(Term value, AtomicsHostCopyTransaction transaction)
        => OpaqueCandidateWithCustody292(
            value,
            transaction,
            null,
            null
        );

    private Term OpaqueCandidateWithCustody292(Term value, MailboxEntryCustody? custody, IDisposable? operation)
    {
        if (Runtime593 is not { MessageSnapshotRouteReady593: true } runtime)
            return value;

        if (!MailboxValueEscape.RequiresDetach(value))
            return value;

        return AtomicsHostAggregate.Publish(transaction => OpaqueCandidateWithCustody292(
            value,
            transaction,
            custody,
            operation
        ));
    }

    private Term OpaqueCandidateWithCustody292(
        Term value,
        AtomicsHostCopyTransaction transaction,
        MailboxEntryCustody? custody,
        IDisposable? operation
    )
    {
        if (Runtime593 is not { MessageSnapshotRouteReady593: true } runtime)
            return value;

        if (!MailboxValueEscape.RequiresDetach(value))
            return value;

        using MailboxPreparedLoaderRead? preparedRead = custody?.BorrowPreparedRead292(runtime, value, operation);
        Term portable = preparedRead is null
            ? OwnedTermDetachedCopy.CopyAtomics586(
                runtime,
                value,
                exportHostAtomics586: true,
                hostCopies591: transaction
            )
            : OwnedTermDetachedCopy.CopyMailboxPrepared292(
                runtime,
                value,
                transaction,
                preparedRead
            );

        return NativeResourceRoots.Contains524(portable)
            ? NativeTermHostScope524.AdmitCurrent524(runtime, portable) : portable;
    }

    internal int AdmittedCount593
    {
        get
        {
            lock (gate) return admittedCount;
        }
    }

    internal Task DrainPayloadRoots593() => PayloadRetirements593.DrainAsync();
}
