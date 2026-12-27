namespace Erlang;

// save_stacktrace in beam_common.c stores a bounded trace buffer, the
// argument spine and optional error_info until build_stacktrace. Store
// the actual exception class, current MFA and continuation frames as
// scanned guest words. No native instruction pointer escapes to a term.
internal sealed class ProcessTraceBuffer(TupleTerm packet, Term currentSource)
{
    private const int CurrentFields = 4;
    private const int FrameFields = 4;
    private const int Module = 1;
    private const int Function = 2;
    private const int Arity = 3;
    private const int TupleHeader = 1;
    private const int PairWords = 3;
    private const int CellWords = 2;
    private const int PacketWords = 4;
    private const int FormatterWords = 6;

    internal Term RootGraph() => Term.Tuple(packet, currentSource);

    internal string ExceptionClass => ((Atom)((TupleTerm)packet.Items[0]).Items[0]).Name;

    internal static ProcessTraceBuffer? TrySave(ProcessTermFrame owner, ErlangException error, ProcessContext context)
    {
        if (error.StackTraceTerm is not Cons { Head: TupleTerm { Items.Count: FrameFields } first } trace)
            return null;
        var frames = Cons.Items(trace.Tail).ToArray();
        if (frames.Any(item => item is not TupleTerm { Items.Count: FrameFields })) return null;

        // The active depth may have changed since capture. Never truncate
        // an already saved trace at a later catch boundary.
        int capacity = Math.Max(frames.Length, Math.Max(1, context.Runtime.BacktraceDepth) - 1);
        var cells = new Term[checked(CurrentFields + capacity)];
        cells[0] = Term.A(error.ExceptionClass);
        cells[Module] = first.Items[0];
        cells[Function] = first.Items[1];
        cells[Arity] = first.Items[2] is Integer count ? count : Nil.Value;
        frames.CopyTo(cells, CurrentFields);
        Array.Fill<Term>(
            cells,
            Nil.Value,
            CurrentFields + frames.Length,
            capacity - frames.Length
        );

        // Each HAlloc in save_stacktrace gets an independent decision.
        // Do not consume the ordinary heap for an entire overflow request.
        ProcessTermSlab? Reserve(int words)
            => context.TermHeap506.ReserveBifWords(words, context.StackWords(0));

        Term body = owner.CreateSnapshotTuple(owner.Reserve(), cells, Reserve(cells.Length + TupleHeader));
        Term location = first.Items[3];
        Term? formatter = null;
        Term source = Nil.Value;
        if (location is Cons
            {
                Head: TupleTerm { Items: [Atom { Name: ErlangSourceLocationNames.File }, _] } file,
                Tail: Cons { Head: TupleTerm { Items: [Atom { Name: ErlangSourceLocationNames.Line }, _] } line, Tail: var suffix }
            }
            && suffix is Nil or Cons { Head: TupleTerm { Items: [Atom { Name: RuntimeExceptionNames.ErrorInfo }, MapTerm] }, Tail: Nil })
        {
            source = Term.List(file, line);
            location = suffix;
        }
        if (location is Cons { Head: TupleTerm { Items: [Atom { Name: RuntimeExceptionNames.ErrorInfo }, MapTerm map] }, Tail: Nil })
        {
            // A standard BIF creates its formatter. error/3 already owns
            // the map supplied in the option list and reuses that object.
            formatter = !error.HasErrorArguments && map.Entries.Count == 1 && map.Entries.First() is { Key: Atom, Value: Atom }
                ? owner.AdoptFormatter(owner.Reserve(), map, Reserve(FormatterWords))
                : owner.AdoptExpression511(map);
        }

        Term arguments = Nil.Value;
        if (error.HasErrorArguments && first.Items[2] is Cons supplied)
            arguments = owner.AdoptExpression511(supplied);
        else if (first.Items[2] is not Integer)
        {
            if (first.Items[2] is not (Cons or Nil)) return null;
            var values = Cons.Items(first.Items[2]).ToArray();
            // A native exception can carry portable operands. Restore real
            // local edges before the raw trace becomes their only root.
            var adopted = new Dictionary<Term, Term>(ReferenceEqualityComparer.Instance);
            for (int i = 0; i < values.Length; i++)
            {
                Term value = values[i];
                if (ImmediateTermRoot.IsEmpty(value)) continue;
                if (!adopted.TryGetValue(value, out Term? local))
                    adopted.Add(value, local = owner.AdoptExpression511(value));
                values[i] = local;
            }
            var fragment = Reserve(checked(values.Length * CellWords));
            int slot = owner.Reserve();
            for (int i = values.Length - 1; i >= 0; i--)
                arguments = owner.CreateSnapshotCons(
                    slot,
                    values[i],
                    arguments,
                    fragment
                );
        }
        var packaging = Reserve(PacketWords + (formatter is null ? 0 : PairWords + CellWords));
        if (formatter is not null)
        {
            var pair = owner.CreateSnapshotTuple(owner.Reserve(), [Term.A(RuntimeExceptionNames.ErrorInfo), formatter], packaging);
            location = owner.CreateSnapshotCons(
                owner.Reserve(),
                pair,
                Nil.Value,
                packaging
            );
        }
        Term result = owner.CreateSnapshotTuple(owner.Reserve(), [body, arguments, location], packaging);

        return new((TupleTerm)result, source);
    }

    internal Term Build()
    {
        var cells = ((TupleTerm)packet.Items[0]).Items;
        var frames = new List<Term>
        {
            Term.Tuple(
                cells[Module],
                cells[Function],
                cells[Arity] is Integer count ? count : packet.Items[1],
                currentSource is Nil ? packet.Items[2] : BuildLocation(currentSource, packet.Items[2])
            )
        };
        for (int i = CurrentFields; i < cells.Count && cells[i] is TupleTerm frame; i++)
            frames.Add(Term.Tuple(
                frame.Items[0],
                frame.Items[1],
                frame.Items[2],
                BuildLocation(frame.Items[3])
            ));

        return Cons.From(frames);
    }

    // File character lists are shared code data. Each cooked stack frame
    // creates fresh file/line pairs and list cells around them.
    private static Term BuildLocation(Term value, Term? extra = null)
        => value is Cons
        {
            Head: TupleTerm { Items: [Atom { Name: ErlangSourceLocationNames.File } key, var file] },
            Tail: Cons { Head: TupleTerm { Items: [Atom { Name: ErlangSourceLocationNames.Line } marker, var number] }, Tail: Nil }
        }
            ? new Cons(Term.Tuple(key, file), new Cons(Term.Tuple(marker, number), extra ?? Nil.Value)) : value;
}
