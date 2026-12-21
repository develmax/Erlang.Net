using System.Text;

namespace Erlang;

internal sealed partial class RuntimeDdllParent
{
    // Caller holds the shared runtime gate. This is a linked descriptor list,
    // not dictionary enumeration; native registry adds prepend and may duplicate.
    private DdllParentRow? Find(ErlDriverName name)
        => drivers.FirstOrDefault(row => row.Name.Key == name.Key);

    private static Term NativeName(DdllParentRow row)
        => Term.A(Encoding.Latin1.GetString(row.Name.Bytes));

    private static Term SoftError(string reason)
        => Term.Tuple(Term.A(DdllParentAtoms.Error), Term.A(reason));

    private static Term Ok(string status, ReferenceTerm? monitor = null)
        => monitor is null
            ? Term.Tuple(Term.A(DdllParentAtoms.Ok), Term.A(status))
            : Term.Tuple(Term.A(DdllParentAtoms.Ok), Term.A(status), monitor);

    private Term LoadedDriversCore()
    {
        Term result = Nil.Value;
        foreach (var row in drivers)
            result = new Cons(Cons.From(row.Name.Bytes.ToArray().Select(value => (Term)Term.I(value))), result);

        return Term.Tuple(Term.A(DdllParentAtoms.Ok), result);
    }

    private Term InfoCore(ErlDriverName name, Term item)
    {
        DdllParentRow row = Find(name) ?? throw new ErlangException(ErlangErrorReasons.BadArgument);
        if (item is not Atom key) throw new ErlangException(ErlangErrorReasons.BadArgument);
        bool permanent = row.State == DdllParentStateKind.Permanent;
        switch (key.Name)
        {
            case DdllParentAtoms.DriverOptions:
                return row.Linked ? Term.A(DdllParentAtoms.Linked)
                    : row.KillPorts ? Term.List(Term.A(DdllParentAtoms.KillPorts)) : Nil.Value;
            case DdllParentAtoms.PortCount:
                return row.Linked ? Term.A(DdllParentAtoms.Linked)
                    : permanent ? Term.A(DdllParentAtoms.Permanent) : Term.I(row.ActivePortCount1311);
            case DdllParentAtoms.Linked:
                return CoreModules.Boolean(row.Linked);
            case DdllParentAtoms.Permanent:
                return CoreModules.Boolean(permanent);
            case DdllParentAtoms.Processes:
                return ProcessInfoCore(row, DdllParentReferenceKind.Loaded);
            case DdllParentAtoms.AwaitingLoad:
                return ProcessInfoCore(row, DdllParentReferenceKind.AwaitingLoad);
            case DdllParentAtoms.AwaitingUnload:
                return ProcessInfoCore(row, DdllParentReferenceKind.AwaitingUnload);
            default:
                throw new ErlangException(ErlangErrorReasons.BadArgument);
        }
    }

    private static Term ProcessInfoCore(DdllParentRow row, DdllParentReferenceKind filter)
    {
        if (row.Linked) return Term.A(DdllParentAtoms.Linked);
        if (row.State == DdllParentStateKind.Permanent) return Term.A(DdllParentAtoms.Permanent);
        var order = new List<Pid>();
        var counts = new Dictionary<Pid, int>();
        foreach (var reference in row.Processes)
        {
            var kind = reference.Kind == DdllParentReferenceKind.AwaitingUnloadOnly
                ? DdllParentReferenceKind.AwaitingUnload : reference.Kind;
            if (kind != filter) continue;
            if (counts.TryGetValue(reference.Owner, out int count)) counts[reference.Owner] = checked(count + 1);
            else
            {
                order.Add(reference.Owner);
                counts.Add(reference.Owner, 1);
            }
        }
        Term result = Nil.Value;
        foreach (Pid pid in order)
            result = new Cons(Term.Tuple(pid, Term.I(counts[pid])), result);

        return result;
    }

    private ReferenceTerm AddMonitor(DdllParentRow row, Pid caller, DdllParentReferenceKind kind)
    {
        ReferenceTerm reference = runtime.MakeReference();
        row.Processes.AddFirst(new DdllParentProcessReference(caller, kind, reference));

        return reference;
    }

    private void Notify(
        Pid target,
        ReferenceTerm reference,
        Term name,
        string direction,
        Term tag
    )
        => runtime.SendSystem(target, Term.Tuple(
            Term.A(direction),
            reference,
            Term.A(DdllParentAtoms.Driver),
            name,
            tag
        ));

    private void NotifyAll(
        DdllParentRow row,
        Func<DdllParentReferenceKind, bool> selected,
        string direction,
        Term tag
    )
    {
        for (var node = row.Processes.First; node is not null;)
        {
            var next = node.Next;
            var value = node.Value;
            if (selected(value.Kind))
            {
                row.Processes.Remove(node);
                Notify(
                    value.Owner,
                    value.Monitor!,
                    NativeName(row),
                    direction,
                    tag
                );
            }
            node = next;
        }
    }

    private ReferenceTerm MonitorCore(
        Pid caller,
        Term type,
        Term description,
        CancellationToken cancellation
    )
    {
        if (type is not Atom { Name: DdllParentAtoms.Driver }
            || description is not TupleTerm { Items.Count: 2 } tuple)
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        ErlDriverName name = ErlDriverName.Parse(tuple.Items[0], cancellation);
        if (tuple.Items[1] is not Atom { Name: DdllParentAtoms.Loaded or DdllParentAtoms.Unloaded or DdllParentAtoms.UnloadedOnly } state)
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        DdllParentRow? row = Find(name);
        string? direction = null, tag = null;
        if (row is null)
        {
            direction = DdllParentAtoms.Down;
            tag = DdllParentAtoms.Unloaded;
        }
        else if (row.Linked || row.State == DdllParentStateKind.Permanent)
        {
            direction = DdllParentAtoms.Up;
            tag = DdllParentAtoms.Permanent;
        }
        else if (state.Name == DdllParentAtoms.Loaded)
        {
            if (row.State == DdllParentStateKind.Healthy)
            {
                direction = DdllParentAtoms.Up;
                tag = DdllParentAtoms.Loaded;
            }
            else if (row.State is DdllParentStateKind.Unloading or DdllParentStateKind.ForceUnloading)
            {
                direction = DdllParentAtoms.Down;
                tag = DdllParentAtoms.LoadCancelled;
            }
        }
        if (direction is not null)
        {
            ReferenceTerm immediate = runtime.MakeReference();
            Notify(
                caller,
                immediate,
                tuple.Items[0],
                direction,
                Term.A(tag!)
            );

            return immediate;
        }

        return AddMonitor(
            row!,
            caller,
            state.Name == DdllParentAtoms.Loaded
            ? DdllParentReferenceKind.AwaitingLoad : state.Name == DdllParentAtoms.Unloaded
                ? DdllParentReferenceKind.AwaitingUnload : DdllParentReferenceKind.AwaitingUnloadOnly
        );
    }

    private Term DemonitorCore(Pid caller, Term term)
    {
        if (term is not ReferenceTerm reference || !runtime.DriverInternalReference422(reference))
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        foreach (var row in drivers)
        {
            for (var node = row.Processes.First; node is not null; node = node.Next)
                if (node.Value.Kind != DdllParentReferenceKind.Loaded
                    && node.Value.Owner.Equals(caller) && node.Value.Monitor!.Equals(reference))
                {
                    row.Processes.Remove(node);

                    return Term.A(ErlangBooleanAtoms.True);
                }
        }

        return Term.A(ErlangBooleanAtoms.True);
    }
}
