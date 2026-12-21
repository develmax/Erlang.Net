namespace Erlang;

internal static class DistSpawnNative
{
    internal static bool TryCapture(
        ProcessRuntime? owner,
        string module,
        string function,
        int arity,
        out ErlangFunction body
    )
    {
        body = null!;
        if (owner is null || module != DistSpawnNames.Module || function != DistSpawnNames.Function || arity != DistSpawnNames.Arity) return false;
        body = async (c, a) =>
        {
            if (!ReferenceEquals(c.Runtime, owner) || a.Count != DistSpawnNames.Arity) throw new InvalidOperationException(DistSpawnNames.Foreign);
            owner.RequireInternalPortActor416(c);
            if (a[0] is not Atom node || node.Name == owner.Node || a[1] is not TupleTerm { Items: [Atom moduleName, Atom functionName, var arguments] }) return Term.A(DistSpawnNames.BadArgument);
            Term tail = arguments;
            while (tail is Cons arg)
            {
                c.Cancellation.ThrowIfCancellationRequested();
                tail = arg.Tail;
            }
            if (tail is not Nil) return Term.A(DistSpawnNames.BadArgument);
            bool request = a[3].Equals(Term.A(DistSpawnNames.Request));
            var values = new List<Term>();
            tail = a[2];
            ProcessSpawnRequestOptions parsed = ProcessSpawnRequestOptions.Parse(values, true);
            while (tail is Cons option)
            {
                c.Cancellation.ThrowIfCancellationRequested();
                if (!request && option.Head is TupleTerm { Items: [Atom { Name: ProcessSpawnRequestNames.Reply or ProcessSpawnRequestNames.ReplyTag }, _] }) return Term.A(DistSpawnNames.BadArgument);
                values.Add(option.Head);
                parsed = ProcessSpawnRequestOptions.Parse(values, true);
                tail = option.Tail;
                if (parsed.BadOptions) break;
            }
            if (parsed.BadOptions)
            {
                if (!request) return Term.A(DistSpawnNames.BadArgument);

                return owner.FailNativeDistSpawn430(
                    c,
                    parsed,
                    DistSpawnNames.BadOptions,
                    false,
                    true
                );
            }
            if (tail is not Nil) return Term.A(DistSpawnNames.BadArgument);
            var description = SequenceSpawnDescription.Module(
                moduleName,
                functionName,
                arguments,
                a[2]
            );

            return await owner.DistributionPending.StartNativeDistSpawn430(
                c,
                node,
                description,
                parsed,
                request
            );
        };

        return true;
    }
}
