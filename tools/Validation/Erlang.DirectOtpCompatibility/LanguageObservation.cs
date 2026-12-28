using Erlang;
using static DirectCheckNames;
using static Erlang.Term;
using static LanguageCheckNames;

internal static class LanguageObservation
{
    internal static Term Describe(Term value)
    {
        switch (value)
        {
            case FunctionTerm { ExternalIdentity: { } identity }:
                return Tuple(
                    A(External),
                    identity.Module,
                    identity.Function,
                    I(identity.Arity)
                );
            case FunctionTerm { LocalIdentity: { Name: Atom name } local } function:
                return Tuple(
                    A(Local),
                    local.Module,
                    name,
                    I(function.Arity),
                    I(local.Index),
                    local.Unique,
                    Cons.From(function.Environment.Select(Describe))
                );
            case FunctionTerm:
                throw new InvalidDataException(Invalid);
            case Cons:
                var items = new List<Term>();
                while (value is Cons cell)
                {
                    items.Add(Describe(cell.Head));
                    value = cell.Tail;
                }

                return Cons.From(items, Describe(value));
            case TupleTerm tuple:
                return Tuple(tuple.Items.Select(Describe).ToArray());
            case MapTerm map:
                return new MapTerm(map.Entries.Select(pair =>
                    new KeyValuePair<Term, Term>(Describe(pair.Key), Describe(pair.Value))));
            default:
                return value;
        }
    }

    private static async ValueTask<Term> Call(ProcessContext context, DirectProbe test)
    {
        Term[] arguments = test.Arguments;
        bool keyword = test.Module == Features && test.Function is Keywords or Initialize or Update;
        if (keyword)
        {
            if (arguments[^1] is not Atom { Name: IntegerPredicate })
                throw new InvalidDataException(Invalid);
            arguments = arguments.ToArray();
            var identity = new ExternalFunctionIdentity(A(ErlangModule), A(IntegerPredicate), 1);
            arguments[^1] = context.Runtime.Functions.External(context.Runtime, identity);
        }
        try
        {
            Term result = await context.Runtime.Modules.Call(
                context,
                test.Module,
                test.Function,
                arguments
            );
            if (!keyword || result is not TupleTerm
                {
                    Items: [Atom { Name: Success }, TupleTerm { Items: [_, FunctionTerm predicate] } pair]
                })
                return Tuple(A(Value), Describe(result));
            var projected = Describe(pair);
            var checks = new List<Term>();
            Term[] samples = [.. Words.Select(A), I(0), A(AdditionalWord), new FloatTerm(23.5)];
            foreach (var word in samples)
                checks.Add(await predicate.Invoke(context, [word]));

            return Tuple(A(Value), Tuple(A(Success), projected, Cons.From(checks)));
        }
        catch (ErlangException error)
        {
            return Tuple(
                A(ExceptionTag),
                A(error.ExceptionClass),
                Describe(error.Reason),
                Describe(error.StackTraceTerm)
            );
        }
    }

    internal static async Task<DirectObservation[]> Observe(ProcessRuntime runtime, DirectProbe[] batch)
    {
        var done = new TaskCompletionSource<DirectObservation[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = runtime.Spawn(async context =>
        {
            try
            {
                var rows = new List<DirectObservation>();
                foreach (var entry in batch)
                    rows.Add(new(entry, await Call(context, entry)));
                done.TrySetResult(rows.ToArray());
            }
            catch (Exception error)
            {
                done.TrySetException(error);
            }

            return Nil.Value;
        });
        var results = await done.Task.WaitAsync(DirectCheckNames.Timeout);
        await worker.Completion.WaitAsync(DirectCheckNames.Timeout);

        return results;
    }
}
