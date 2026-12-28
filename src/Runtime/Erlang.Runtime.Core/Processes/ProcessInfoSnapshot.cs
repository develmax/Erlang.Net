using System.Runtime.ExceptionServices;

namespace Erlang;

// Also serves as the composite origin's disposable group after handoff.
internal sealed class ProcessInfoSnapshot : IDisposable
{
    internal MailboxSnapshot? Messages { get => messages; set => messages = value; }
    internal Term Value { get; set; } = ProcessInfoAtoms.Undefined;
    internal long? ReductionCount { get; init; }
    internal int InspectionReductions { get; set; }
    internal bool RepeatedFields { get; set; }
    internal bool SelfQuery { get; init; }
    private const int MagicScanCost = 10;

    // erl_bif_info.c charges each computed plain selector once, and
    // each keyed lookup separately. The observation precedes the charge.
    internal void ChargeSelector(ProcessContext owner, ProcessInfoItem key, Term value)
    {
        int extra = key.Name switch
        {
            ProcessInfoResourceNames.MagicReference => MagicScanCost,
            ProcessInfoResourceNames.TotalHeapSize when owner.Mailbox.MessageQueuePlacementMode == ProcessMessageQueueDataMode.OnHeap
                => owner.Mailbox.AdmittedMessages / ProcessMemoryLayout.MessagesPerReduction,
            ProcessInfoNames.Dictionary when key.DictionaryKey is null && !owner.Sensitive
                => owner.Dictionary.Count / ProcessMemoryLayout.MessagesPerReduction,
            ProcessInfoNames.Links or ProcessInfoNames.Monitors or ProcessInfoNames.MonitoredBy
                or ProcessInfoLogicalNames.Suspending or ProcessInfoNames.Messages
                => Cons.Items(value).Count() / ProcessMemoryLayout.MessagesPerReduction,
            _ => 0
        };
        InspectionReductions = (int)Math.Min(int.MaxValue / 2, (long)InspectionReductions + 1 + extra);
    }

    internal ProcessTermFrame? LocalFrame { get; private set; }

    private static OwnedTermInvocation? LocalInvocation(ProcessRuntime runtime, ProcessContext? requester)
    {
        OwnedTermInvocation? active = OwnedTermInvocation.Active;

        return requester is not null && active is { IsDisposed: false, CanBorrow507: true }
            && ReferenceEquals(active.Runtime, runtime) && active.OwnsContext507(requester)
            && ReferenceEquals(requester.CurrentOwned506, active)
            && active.BindingKind507 == OwnedBindingKind.RuntimeRead535
            && RuntimeActorExecutionTurn.IsOwnedBy(requester) ? active : null;
    }

    internal void PrepareLocalLookups(ProcessRuntime runtime, ProcessContext self)
        => LocalFrame = LocalInvocation(runtime, self)?.Frame;

    internal Exception? Failure { get; set; }

    internal void RequireSuccess()
    {
        if (Failure is { } failure) ExceptionDispatchInfo.Capture(failure).Throw();
        if (Messages?.Failure is { } messageFailure) ExceptionDispatchInfo.Capture(messageFailure).Throw();
    }

    internal ModuleLiteralRoots? RetainLiteralRoots801() => Messages?.RetainLiteralRoots801();

    internal Term Complete(ProcessRuntime runtime, ProcessContext? requester)
        => CompleteWithLiteral801(runtime, requester, null);

    internal Term CompleteWithLiteral801(
        ProcessRuntime runtime,
        ProcessContext? requester,
        ModuleLiteralRoots? carriedLiteral801
    )
    {
        RequireSuccess();
        OwnedTermInvocation? active = LocalInvocation(runtime, requester);
        if (LocalFrame is not null && !ReferenceEquals(LocalFrame, active?.Frame))
            throw new InvalidOperationException(MailboxSnapshotNames.InvalidAdmission);
        if (active is not null)
        {
            // The actual snapshot interests stay held through cross-process
            // import. Target fragments are not requester-local guest roots.
            using ModuleLiteralRoots? capturedLiteral801 = RetainLiteralRoots801();
            using ModuleLiteralRoots? combinedLiteral801 = ModuleLiteralRoots.RetainCombined801(
                [capturedLiteral801, carriedLiteral801]);

            if (Value is Cons && (RepeatedFields || LocalFrame is not null))
                return ImportFields(runtime, active.Frame, combinedLiteral801);
            if (Value is TupleTerm && LocalFrame is not null)
                return LocalFrame.AdoptGuestInto507(LocalFrame.Reserve(), Value);

            return MailboxValueEscape.ImportGuestWithLiteral801(
                runtime,
                active.Frame,
                Value,
                combinedLiteral801
            );
        }

        // Ordinary snapshots already contain portable values. Avoid changing
        // public callback/term identity through an unnecessary whole-graph copy.
        if (!MailboxValueEscape.RequiresDetach(Value)) return Value;

        return AtomicsHostAggregate.Publish(transaction =>
        {
            Term Export(Term value)
            {
                if (!MailboxValueEscape.RequiresDetach(value)) return value;
                Term portable = OwnedTermDetachedCopy.CopyAtomics586(
                    runtime,
                    value,
                    exportHostAtomics586: true,
                    hostCopies591: transaction
                );

                return NativeResourceRoots.Contains524(portable)
                    ? NativeTermHostScope524.AdmitCurrent524(runtime, portable) : portable;
            }

            Term Field(Term field)
            {
                // This class holds the actual process_info projection produced
                // by ReadProcessInfoSnapshot601, not arbitrary user metadata.
                if (field is TupleTerm { Items.Count: 2 } pair
                    && pair.Items[0] is Atom { Name: ProcessInfoNames.Messages })
                {
                    if (!MailboxValueEscape.RequiresDetach(pair.Items[1])) return pair;

                    return Term.Tuple(pair.Items[0], Cons.From(Cons.Items(pair.Items[1]).Select(Export)));
                }

                return Export(field);
            }

            return Value is TupleTerm ? Field(Value)
                : Value is Cons ? Cons.From(Cons.Items(Value).Select(Field)) : Export(Value);
        });
    }

    private Term ImportFields(ProcessRuntime runtime, ProcessTermFrame frame, ModuleLiteralRoots? literals)
    {
        // Snapshot ownership is still live. Only the top-level fields are
        // shared. Copy nested foreign payloads with the usual mailbox rules.
        var imported = new Dictionary<string, Term>(StringComparer.Ordinal);
        var pairs = new List<Term>();
        foreach (Term field in Cons.Items(Value))
        {
            Term key = ((TupleTerm)field).Items[0];
            string? name = (key as Atom)?.Name;
            if (name is not null && imported.TryGetValue(name, out var local))
            {
                pairs.Add(local);
                continue;
            }
            local = LocalFrame is not null && (name is null or ProcessInfoNames.Label)
                ? frame.AdoptGuestInto507(frame.Reserve(), field)
                : MailboxValueEscape.ImportGuestWithLiteral801(
                    runtime,
                    frame,
                    field,
                    literals
                );
            if (name is not null) imported.Add(name, local);
            pairs.Add(local);
        }

        return frame.AdoptGuestInto507(frame.Reserve(), Cons.From(pairs));
    }

    internal Term CompleteAndDispose(ProcessRuntime runtime, ProcessContext? requester)
    {
        Exception? primary = null;
        try
        {
            return Complete(runtime, requester);
        }
        catch (Exception error)
        {
            primary = error;
            throw;
        }
        finally
        {
            try
            {
                Dispose();
            }
            catch (Exception cleanup) when (primary is not null)
            {
                throw new AggregateException(primary, cleanup);
            }
        }
    }

    internal AtomicsHostCopyTransaction CreateDictionaryHostCopies611()
    {
        var copies = new AtomicsHostCopyTransaction();
        // Allocations occur before this holder owns any native Host ticket.
        // Capture is serialized before publication; origin disposal begins only
        // after capture completes or records its failure.
        var node = new DictionaryHostCopies(copies, dictionaryHostCopies611);
        dictionaryHostCopies611 = node;

        return copies;
    }

    public void Dispose()
    {
        MailboxSnapshot? capturedMessages = Interlocked.Exchange(ref messages, null);
        DictionaryHostCopies? copies = Interlocked.Exchange(ref dictionaryHostCopies611, null);
        Exception? messageFailure = null;
        try
        {
            capturedMessages?.Dispose();
        }
        catch (Exception error)
        {
            messageFailure = error;
        }
        bool copyFailure = false;
        for (DictionaryHostCopies? node = copies; node is not null; node = node.Next)
            try
            {
                node.Copies.Dispose();
            }
            catch (Exception error)
            {
                node.Failure = error;
                copyFailure = true;
            }
        // No error aggregation allocation can prevent an independent release.
        if (messageFailure is not null || copyFailure)
            throw new AggregateException(Failures611(messageFailure, copies));
    }

    private static IEnumerable<Exception> Failures611(Exception? messageFailure, DictionaryHostCopies? copies)
    {
        if (messageFailure is not null) yield return messageFailure;
        for (DictionaryHostCopies? node = copies; node is not null; node = node.Next)
            if (node.Failure is { } failure) yield return failure;
    }

    private sealed class DictionaryHostCopies(AtomicsHostCopyTransaction copies, DictionaryHostCopies? next)
    {
        internal AtomicsHostCopyTransaction Copies { get; } = copies;
        internal DictionaryHostCopies? Next { get; } = next;
        internal Exception? Failure { get; set; }
    }

    private DictionaryHostCopies? dictionaryHostCopies611;

    private MailboxSnapshot? messages;
}
