namespace Erlang.Tests;

// Coverage/role authentication is separate from the exact whole-wire comparison.
// Nothing here removes an error frame, map field or reference from retained ETF.
internal static class OriginalCountersProtocol
{
    internal static OriginalCountersObservation Read(Term worker)
    {
        var outer = Tuple(worker, 2);
        Require(outer.Items[1].Equals(Term.A(OriginalCountersFields.Normal)));
        var result = Tuple(outer.Items[0], 2);
        Require(result.Items[0].Equals(Term.A(OriginalCountersFields.Returned)));
        var body = Tuple(result.Items[1], 2);
        Require(body.Items[0].Equals(Term.A(OriginalCountersFields.Counters591)));
        var fields = Fields(
            body.Items[1],
            [OriginalCountersFields.Profile, OriginalCountersFields.Families, OriginalCountersFields.InvalidNew, OriginalCountersFields.NativeFamily, OriginalCountersFields.SchedulerHandoff]
        );
        var profileFields = Fields(
            fields[OriginalCountersFields.Profile],
            [OriginalCountersFields.Wordsize, OriginalCountersFields.Schedulers, OriginalCountersFields.SchedulersOnline, OriginalCountersFields.DebugCompiled]
        );
        var profile = new OriginalCountersProfile(
            Int(profileFields[OriginalCountersFields.Wordsize]),
            Int(profileFields[OriginalCountersFields.Schedulers]),
            Int(profileFields[OriginalCountersFields.SchedulersOnline]),
            Boolean(profileFields[OriginalCountersFields.DebugCompiled])
        );
        Require(profile.WordSize == OriginalCountersNames.RequiredWordSize && profile.Schedulers > 0
            && profile.Schedulers <= OriginalCountersNames.MaximumSchedulers && profile.Online > 0 && profile.Online <= profile.Schedulers);
        var roles = new Dictionary<string, ReferenceTerm>(StringComparer.Ordinal);
        Term[] families = List(fields[OriginalCountersFields.Families]);
        Require(families.Length == 3);
        for (int index = 0; index < 3; index++)
        {
            var family = Tuple(families[index], 2);
            Term expected = index == 0 ? Nil.Value : Term.List(Term.A(index == 1 ? OriginalCountersFields.Atomics : OriginalCountersFields.WriteConcurrency));
            Require(family.Items[0].Equals(expected));
            var f = Fields(
                family.Items[1],
                [OriginalCountersFields.HandleWitness, OriginalCountersFields.Initial, OriginalCountersFields.Wrap, OriginalCountersFields.SubWrap, OriginalCountersFields.UnsignedIncrement, OriginalCountersFields.CompleteInfo, OriginalCountersFields.InvalidGet, OriginalCountersFields.InvalidPut, OriginalCountersFields.InvalidAdd]
            );
            var wrapper = Tuple(f[OriginalCountersFields.HandleWitness], 2);
            Require(wrapper.Items[0].Equals(Term.A(index < 2 ? OriginalCountersFields.Atomics : OriginalCountersFields.WriteConcurrency)));
            Role(roles, OriginalCountersNames.RoleNames[index], wrapper.Items[1]);
            Require(List(f[OriginalCountersFields.Initial]).Length == 9 && List(f[OriginalCountersFields.Initial]).All(x => x.Equals(Term.I(0))));
            Require(f[OriginalCountersFields.Wrap].Equals(Term.I(long.MinValue)) && f[OriginalCountersFields.SubWrap].Equals(Term.I(long.MaxValue))
                && f[OriginalCountersFields.UnsignedIncrement].Equals(Term.I(6)) && f[OriginalCountersFields.CompleteInfo] is MapTerm);
            Raised(f[OriginalCountersFields.InvalidGet], 5);
            Raised(f[OriginalCountersFields.InvalidPut], 4);
            Raised(f[OriginalCountersFields.InvalidAdd], 4);
            foreach (Term error in List(f[OriginalCountersFields.InvalidGet])) FirstArgument(
                error,
                OriginalCountersFields.Counters,
                OriginalCountersFields.Get,
                f[OriginalCountersFields.HandleWitness]
            );
            foreach (Term error in List(f[OriginalCountersFields.InvalidPut])) FirstArgument(
                error,
                OriginalCountersFields.Counters,
                OriginalCountersFields.Put,
                f[OriginalCountersFields.HandleWitness]
            );
            foreach (Term error in List(f[OriginalCountersFields.InvalidAdd])) FirstArgument(
                error,
                OriginalCountersFields.Counters,
                OriginalCountersFields.Add,
                f[OriginalCountersFields.HandleWitness]
            );
        }
        Raised(fields[OriginalCountersFields.InvalidNew], 8);
        var native = Fields(
            fields[OriginalCountersFields.NativeFamily],
            [OriginalCountersFields.HandleWitness, OriginalCountersFields.WrongKindWitness, OriginalCountersFields.Initial, OriginalCountersFields.Added, OriginalCountersFields.Put, OriginalCountersFields.CompleteInfo, OriginalCountersFields.NewErrors, OriginalCountersFields.WrongKind, OriginalCountersFields.BadReference, OriginalCountersFields.IndexErrors]
        );
        Role(roles, OriginalCountersNames.RoleNames[3], native[OriginalCountersFields.HandleWitness]);
        Role(roles, OriginalCountersNames.RoleNames[4], native[OriginalCountersFields.WrongKindWitness]);
        Require(native[OriginalCountersFields.Initial].Equals(Term.I(0)) && native[OriginalCountersFields.Added].Equals(Term.I(-1))
            && native[OriginalCountersFields.Put].Equals(Term.I(long.MinValue)) && native[OriginalCountersFields.CompleteInfo] is MapTerm);
        Raised(native[OriginalCountersFields.NewErrors], 5);
        Raised(native[OriginalCountersFields.IndexErrors], 5);
        RaisedOne(native[OriginalCountersFields.WrongKind]);
        RaisedOne(native[OriginalCountersFields.BadReference]);
        foreach (Term error in List(native[OriginalCountersFields.IndexErrors])) FirstArgument(
            error,
            OriginalCountersFields.ErtsInternal,
            OriginalCountersFields.CountersGet,
            native[OriginalCountersFields.HandleWitness]
        );
        FirstArgument(
            native[OriginalCountersFields.WrongKind],
            OriginalCountersFields.ErtsInternal,
            OriginalCountersFields.CountersGet,
            native[OriginalCountersFields.WrongKindWitness]
        );
        FirstArgument(
            native[OriginalCountersFields.BadReference],
            OriginalCountersFields.ErtsInternal,
            OriginalCountersFields.CountersInfo,
            Term.A(OriginalCountersFields.NotAReference)
        );
        var scheduler = Fields(
            fields[OriginalCountersFields.SchedulerHandoff],
            [OriginalCountersFields.HandleWitness, OriginalCountersFields.Lanes, OriginalCountersFields.Iterations, OriginalCountersFields.Base, OriginalCountersFields.AfterWorkers, OriginalCountersFields.AfterPut, OriginalCountersFields.AfterAdd, OriginalCountersFields.DownReasons, OriginalCountersFields.CompleteInfo]
        );
        var schedulerHandle = Tuple(scheduler[OriginalCountersFields.HandleWitness], 2);
        Require(schedulerHandle.Items[0].Equals(Term.A(OriginalCountersFields.WriteConcurrency)));
        Role(roles, OriginalCountersNames.RoleNames[5], schedulerHandle.Items[1]);
        int lanes = Math.Min(4, profile.Online);
        Require(List(scheduler[OriginalCountersFields.Lanes]).Select(Int).SequenceEqual(Enumerable.Range(1, lanes))
            && scheduler[OriginalCountersFields.Iterations].Equals(Term.I(200)) && scheduler[OriginalCountersFields.Base].Equals(Term.I(17))
            && scheduler[OriginalCountersFields.AfterWorkers].Equals(Term.I(17 + 200 * lanes))
            && scheduler[OriginalCountersFields.AfterPut].Equals(Term.I(-19)) && scheduler[OriginalCountersFields.AfterAdd].Equals(Term.I(-17))
            && scheduler[OriginalCountersFields.CompleteInfo] is MapTerm);
        Term[] reasons = List(scheduler[OriginalCountersFields.DownReasons]);
        Require(reasons.Length == lanes && reasons.All(x => x.Equals(Term.A(OriginalCountersFields.Normal))));
        Require(roles.Values.Select(DescribeKey).Distinct(StringComparer.Ordinal).Count() == 6);

        return new(profile, roles);
    }

    internal static void Require(bool value)
    {
        if (!value) throw new InvalidDataException(OriginalCountersNames.Failure);
    }

    internal static Dictionary<string, Term> Fields(Term value, string[] expected)
    {
        var fields = new Dictionary<string, Term>(StringComparer.Ordinal);
        foreach (Term entry in List(value))
        {
            var pair = Tuple(entry, 2);
            Require(pair.Items[0] is Atom);
            Require(fields.TryAdd(((Atom)pair.Items[0]).Name, pair.Items[1]));
        }
        Require(fields.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(expected));

        return fields;
    }

    private static void Role(Dictionary<string, ReferenceTerm> roles, string name, Term value)
    {
        Require(value is ReferenceTerm);
        var reference = (ReferenceTerm)value;
        OriginalAtomicsIdentity.ValidateDescriptor(reference);
        Require(roles.TryAdd(name, reference));
    }

    internal static string DescribeKey(ReferenceTerm value)
        => value.Node + OriginalCountersFields.ReferenceDescriptorSeparator + value.Creation + OriginalCountersFields.ReferenceDescriptorSeparator + string.Join(OriginalCountersFields.ReferenceWordSeparator, value.Words);

    internal static TupleTerm Tuple(Term value, int arity)
    {
        Require(value is TupleTerm tuple && tuple.Items.Count == arity);

        return (TupleTerm)value;
    }

    internal static Term[] List(Term value)
    {
        var result = new List<Term>();
        while (value is Cons cell)
        {
            result.Add(cell.Head);
            value = cell.Tail;
        }
        Require(value is Nil);

        return result.ToArray();
    }

    internal static int Int(Term value)
    {
        Require(value is Integer integer && integer.Value >= int.MinValue && integer.Value <= int.MaxValue);

        return (int)((Integer)value).Value;
    }

    private static bool Boolean(Term value)
    {
        Require(value is Atom { Name: OriginalCountersFields.True or OriginalCountersFields.False });

        return ((Atom)value).Name == OriginalCountersFields.True;
    }

    private static void Raised(Term value, int count)
    {
        Term[] entries = List(value);
        Require(entries.Length == count);
        foreach (Term entry in entries) RaisedOne(entry);
    }

    private static void RaisedOne(Term value)
    {
        var outcome = Tuple(value, 4);
        Require(outcome.Items[0].Equals(Term.A(OriginalCountersFields.Raised)) && outcome.Items[1].Equals(Term.A(OriginalCountersFields.Error))
            && outcome.Items[3] is Cons);
        foreach (Term frame in List(outcome.Items[3]))
        {
            var fields = Tuple(frame, 4);
            Require(fields.Items[0] is Atom && fields.Items[1] is Atom);
            Require(fields.Items[2] is Integer or Nil or Cons);
            _ = List(fields.Items[3]);
        }
    }

    private static void FirstArgument(
        Term error,
        string module,
        string function,
        Term expected
    )
    {
        var outcome = Tuple(error, 4);
        Term[] stack = List(outcome.Items[3]);
        Require(stack.Length > 0);
        var frame = Tuple(stack[0], 4);
        Require(frame.Items[0].Equals(Term.A(module)) && frame.Items[1].Equals(Term.A(function)));
        Term[] arguments = List(frame.Items[2]);
        Require(arguments.Length > 0 && arguments[0].Equals(expected));
    }
}
