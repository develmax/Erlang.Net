namespace Erlang;

internal static class DebugDirtyTermCopy
{
    internal static Term Copy(ProcessRuntime runtime, Term source)
        => AtomicsHostAggregate.Publish(transaction => CopySelected595(runtime, source, transaction));

    internal static Term CopySelected595(
        ProcessRuntime runtime,
        Term source,
        AtomicsHostCopyTransaction transaction,
        DebugCopyDestination? destination = null
    )
    {
        // The native copy_struct traversal copies each heap occurrence; do not
        // turn repeated boxed children into a shared memoized output graph.
        // Explicit frames avoid CLR recursion for deep proper/improper lists.
        var stack = new Stack<DebugDirtyCopyFrame>();
        stack.Push(new(source));
        while (true)
        {
            DebugDirtyCopyFrame frame = stack.Peek();
            if (frame.Index < frame.Children.Length)
            {
                stack.Push(new(frame.Children[frame.Index]));
                continue;
            }
            Term copy;
            if (frame.Source is BitString binary)
                copy = CopyBinary(binary, destination);
            else
            {
                copy = Build(
                    runtime,
                    frame.Source,
                    frame.Copied,
                    transaction
                );
                copy = destination?.Adopt(copy) ?? copy;
            }
            stack.Pop();
            if (stack.Count == 0)
            {
                runtime.ObserveIncomingTerm(copy);

                return copy;
            }
            DebugDirtyCopyFrame parent = stack.Peek();
            parent.Copied[parent.Index++] = copy;
        }
    }

    private static Term CopyBinary(BitString binary, DebugCopyDestination? destination)
    {
        PersistentBinarySlice slice = binary.CapturePersistentSlice416();
        using PersistentBinaryBacking? backing = slice.Backing;
        Term copy = backing is null ? new BitString(binary.ToArray(), binary.BitLength)
            : backing.Materialize(slice.BitOffset, slice.BitLength);

        // Keep the actual temporary backing interest until the destination's
        // real native header owns its lease. The copy caller still roots source.
        return destination?.Adopt(copy) ?? copy;
    }

    private static Term Build(
        ProcessRuntime runtime,
        Term source,
        Term[] values,
        AtomicsHostCopyTransaction transaction
    )
    {
        switch (source)
        {
            case Nil:
                return Nil.Value;
            case Atom atom:
                return Term.A(atom.Name);
            case Integer integer:
                return new Integer(integer.Value);
            case FloatTerm number:
                return new FloatTerm(number.Value);
            case Cons:
                return new Cons(values[0], values[1]);
            case TupleTerm { Items.Count: 0 }:
                // OTP's empty tuple is always its global literal.
                return source;
            case TupleTerm:
                return new TupleTerm(values);
            case HamtBitmapTerm node:
                return new HamtBitmapTerm(
                    node.Domain,
                    node.Ownership,
                    node.Bitmap,
                    values
                );
            case MapTerm:
                return new MapTerm(Enumerable.Range(0, values.Length / 2)
                    .Select(index => new KeyValuePair<Term, Term>(values[index * 2], values[index * 2 + 1])));
            case NativeRecordTerm record:
                return new NativeRecordTerm(
                    record.Module,
                    record.Name,
                    record.IsExported,
                    record.FieldNames.Select((name, index) => new KeyValuePair<Atom, Term>(name, values[index]))
                );
            case ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.Counters421 } counters:
                _ = CountersRoots.Direct596(counters, runtime);

                return CountersRoots.HostCopy596(counters, transaction);
            case ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.BinarySearchPattern } program:
                _ = BinaryProgramRoots.Direct598(program, runtime);

                return BinaryProgramRoots.HostCopy598(program, transaction);
            case ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.Regex411 } regex:
                _ = ReMagicRoots.Direct597(regex, runtime);

                return ReMagicRoots.HostCopy597(regex, transaction);
            case ResourceReferenceTerm { ResourceKind: ReferenceResourceKind.Atomics413 } atomics:
                // A copied wrapper owns actual backing custody; the registry
                // Entry deliberately owns neither a Host nor a Guest root.
                // Check this VM before reading a potentially stale header.
                _ = AtomicsRoots.Direct586(atomics, runtime);

                return AtomicsRoots.HostCopy586(atomics, transaction);
            case ResourceReferenceTerm resource:
                // Preserve the existing distinct-kind copy profile. This is
                // not a grant to use another typed native resource payload.
                return new ResourceReferenceTerm(resource.Entry);
            case Pid pid:
                return pid.LocalIdentity is { } pidOwner ? new Pid(pidOwner, pid.Id) : new Pid(pid.Node, pid.Id, pid.Creation);
            case PortTerm port:
                return port.LocalIdentity is { } portOwner ? new PortTerm(portOwner, port.Id) : new PortTerm(port.Node, port.Id, port.Creation);
            case ReferenceTerm reference:
                return new ReferenceTerm(reference);
            case FunctionTerm function:
                IRuntimeStoredFunctionRecipe recipe = RuntimeStoredFunctionRecipes.Capture(runtime, function);
                if (recipe is ExternalStoredFunctionRecipe external)
                    recipe = new DebugDirtyExternalFunctionRecipe(external.Owner, external.Identity);

                return recipe.Rebind(values);
            default:
                throw new NotSupportedException(PersistentArenaNames.Unsupported);
        }
    }
}
