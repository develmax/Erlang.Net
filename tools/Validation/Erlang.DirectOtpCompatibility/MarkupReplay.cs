using Erlang;
using static DirectCheckNames;
using static MarkupCheckNames;

internal static class MarkupReplay
{
    // The oracle records descriptors in the callback slots. The trace
    // cannot select arbitrary code or enable function decoding in ETF.
    private static ExternalFunctionIdentity Identity(LinkedCase test, out Term? state)
    {
        state = null;
        if (test.Name != Library || test.Probe.Module != Library
            || test.Probe.Expected is not TupleTerm { Items: [Atom { Name: Value }, _] }
            || test.Probe.Arguments is not [TupleTerm descriptor, .. var rest]
            || descriptor.Items is not [Atom { Name: ErlangModule } owner, Atom function, var parameter])
            throw new InvalidDataException(Invalid);

        if (test.Kind == Transform && parameter is Integer arity && arity.Value == rest.Length
            && Allowed(test.Probe.Function, function.Name, rest.Length))
            return new ExternalFunctionIdentity(owner, function, rest.Length);
        if (test.Kind == StreamCase && Source(test.Probe.Function) && function.Name == Read
            && rest.Length is 0 or 2 && IsStream(parameter))
        {
            state = parameter;

            return new ExternalFunctionIdentity(owner, function, 1);
        }

        throw new InvalidDataException(Invalid);
    }

    private static bool IsStream(Term current)
    {
        while (current is Cons { Head: TupleTerm { Items: [_, var tail] }, Tail: Nil })
            current = tail;

        return current is Cons { Head: Atom { Name: Done }, Tail: Nil };
    }

    internal static ValueTask<Term> Invoke(ProcessContext context, LinkedCase test)
    {
        var identity = Identity(test, out var state);
        var callback = context.Runtime.Functions.External(context.Runtime, identity);
        Term[] arguments = test.Probe.Arguments.ToArray();
        arguments[0] = state is null ? callback : Term.List(Term.Tuple(callback, state));

        return test.Invoke(context, arguments);
    }

    internal static void Verify()
    {
        var owner = Term.A(ErlangModule);
        var done = Term.List(Term.A(Done));
        var result = Term.Tuple(Term.A(Value), done);
        var descriptor = Term.Tuple(owner, Term.A(Absolute), Term.I(1));
        var reader = Term.Tuple(owner, Term.A(Read), done);
        var map = new LinkedCase(
            Transform,
            Library,
            new DirectProbe(
                Library,
                Map,
                [descriptor, done],
                result
            )
        );
        var stream = new LinkedCase(
            StreamCase,
            Library,
            new DirectProbe(
                Library,
                Expand,
                [reader],
                result
            )
        );

        Reject(map with { Name = Lists });
        Reject(map with { Kind = StreamCase });
        Reject(map with { Probe = map.Probe with { Module = Lists } });
        Reject(map with { Probe = map.Probe with { Function = Expand } });
        Reject(map with { Probe = map.Probe with { Arguments = [descriptor] } });
        Reject(map with { Probe = map.Probe with { Arguments = [Term.Tuple(owner, Term.A(Absolute), Term.I(2)), done] } });
        Reject(map with { Probe = map.Probe with { Arguments = [Term.Tuple(Term.A(Lists), Term.A(Absolute), Term.I(1)), done] } });
        Reject(stream with { Probe = stream.Probe with { Expected = done } });
        Reject(stream with { Probe = stream.Probe with { Arguments = [reader, done] } });
        Reject(stream with { Probe = stream.Probe with { Arguments = [Term.Tuple(owner, Term.A(Absolute), done)] } });
        Reject(stream with { Probe = stream.Probe with { Arguments = [Term.Tuple(owner, Term.A(Read), Nil.Value)] } });
        Reject(stream with { Probe = stream.Probe with { Arguments = [Term.Tuple(owner, Term.A(Read), Term.List(Term.Tuple(owner, owner)))] } });
    }

    private static void Reject(LinkedCase test)
    {
        try
        {
            Identity(test, out _);
        }
        catch (InvalidDataException)
        {
            return;
        }

        throw new InvalidDataException(Invalid);
    }

    // A generated module may depend on another module of this profile.
    // Build exactly its reachable subset for the single-module tests.
    internal static LinkedCheckModule[] Reachable(LinkedCheckModule root, LinkedCheckModule[] modules)
    {
        var byName = modules.ToDictionary(row => row.Base.Name, StringComparer.Ordinal);
        var stack = new Stack<LinkedCheckModule>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        stack.Push(root);
        while (stack.TryPop(out var item))
        {
            if (!seen.Add(item.Base.Name))
                continue;
            foreach (string dependency in item.Dependencies)
            {
                if (byName.TryGetValue(dependency, out var child))
                    stack.Push(child);
            }
        }

        return modules.Where(row => seen.Contains(row.Base.Name)).ToArray();
    }
}
