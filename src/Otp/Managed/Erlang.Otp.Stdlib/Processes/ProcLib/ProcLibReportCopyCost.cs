namespace Erlang.Otp;

// Guest copying work for a nested exit with an unlinked report. The physical
// collector uses nonmoving slabs and has different roots at its safe points.
internal sealed class ProcLibReportCopyCost
{
    private readonly long exitRoots;
    private readonly ulong literalWords;
    private readonly Term own;
    private long envelopeWords;
    private int reportSends;
    private readonly long? singleSweepWords;

    internal long SnapshotWords { get; }

    internal ProcLibReportCopyCost(
        ProcessContext context,
        Term reason,
        Term trace,
        Term initial,
        Term? information,
        Term own
    )
    {
        this.own = own;

        long Size(Term term) => (long)DebugSharingSize.Shared(context.Runtime, term);

        // Source filenames are module literals on BEAM. Only exclude the
        // known source sites, never an equal user-supplied filename.
        var seen = new HashSet<Term>(ReferenceEqualityComparer.Instance);
        for (Term tail = trace; tail is Cons frame; tail = frame.Tail)
        {
            if (frame.Head is TupleTerm { Items: [_, _, _, Cons site] }
                && (ReferenceEquals(site, ProcLibSourceSites.Wake)
                    || ReferenceEquals(site, ProcLibSourceSites.InitialApply)
                    || ReferenceEquals(site, ProcLibSourceSites.Callback))
                && site.Head is TupleTerm { Items: [_, var file] })
            {
                long words = Size(file);
                literalWords += (ulong)words;
                if (seen.Add(file))
                    exitRoots -= words;
            }
        }


        // process_info copies the dictionary into its result. The original
        // key/value tuples remain live independently through exit_p.
        exitRoots += Size(reason) + Size(trace);
        foreach (var pair in context.Dictionary)
            exitRoots += Size(Term.Tuple(pair.Key, pair.Value));
        if (information is not null)
            SnapshotWords = exitRoots + Size(initial) + Size(information);
        else if (literalWords != 0)
        {
            // OTP 29.2.1, nested single-sweep path. The passive GC trace
            // includes 25 transient words beyond the exit roots and report.
            // A sending filter retains three more across this collection.
            singleSweepWords = exitRoots + Size(own) - (long)literalWords + 25;
        }
    }

    internal ulong ObserveSend(Term message)
    {
        // A filter wrapping the existing report allocates a tuple shell.
        // Copying its contents to the receiver is charged by send/2.
        if (ReferenceEquals(message, own))
        {
            reportSends++;

            return literalWords;
        }
        if (message is not TupleTerm tuple) return 0;
        int occurrences = tuple.Items.Count(item => ReferenceEquals(item, own));
        if (occurrences == 0) return 0;
        reportSends += occurrences;
        envelopeWords += tuple.Items.Count + 1;

        return literalWords * (ulong)occurrences;
    }

    // OTP 29.2.1 allocation profile for the nested apply continuation.
    // The filter shell shifts the minor GC across different allocation
    // sites. These are young words at gc_minor_end, excluding the promoted
    // dictionary and exception roots above. See the independent shell sweep
    // in Part 2727. Outside the measured interval use the physical sweep.
    internal long? ExitWords() => SnapshotWords == 0
        ? (reportSends <= 1 && envelopeWords <= 10 ? singleSweepWords + 3 * reportSends : null)
        : envelopeWords switch
        {
            <= 2 => exitRoots,
            <= 4 => exitRoots + 6,
            <= 8 => exitRoots + 24,
            <= 10 => exitRoots + 4,
            _ => null
        };
}
