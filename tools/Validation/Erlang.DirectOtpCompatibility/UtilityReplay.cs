using Erlang;
using static Erlang.Term;
using static UtilityCheckNames;

internal static class UtilityReplay
{
    internal static void AddHost(HashSet<string> declared, List<RuntimeModuleSelection> options)
    {
        if (declared.Remove(RandomModule))
        {
            declared.Add(UtilityCheckNames.Math);
            options.Add(RuntimeModuleSelection.Managed(RandomModule, [DirectCheckNames.ErlangModule, DirectCheckNames.Lists, UtilityCheckNames.Math]));
        }
        if (declared.Remove(MarkupCheckNames.Characters))
            DataReplay.AddHost(declared, options);
    }

    private static FunctionTerm External(ProcessContext context, string function, int arity)
    {
        var identity = new ExternalFunctionIdentity(A(DirectCheckNames.ErlangModule), A(function), arity);

        return context.Runtime.Functions.External(context.Runtime, identity);
    }

    internal static async ValueTask<Term> Call(ProcessContext context, LinkedCase test)
    {
        var args = test.Probe.Arguments;
        if (test.Kind == Keys)
        {
            if (args is not ([Atom { Name: ConvertInteger }, _] or [Integer, Atom { Name: ConvertInteger }, _]))
                throw new InvalidDataException(DirectCheckNames.Invalid);
            var supplied = args.ToArray();
            supplied[^2] = External(context, ConvertInteger, 1);

            return await test.Invoke(context, supplied);
        }
        if (test.Kind != Bind || args is not [Cons { Head: var key, Tail: Nil }, Cons { Head: var value, Tail: Nil },
            Atom { Name: Minimum }, var outer])
            throw new InvalidDataException(DirectCheckNames.Invalid);
        var callback = External(context, Minimum, 2);
        Term result = await test.Invoke(context, [args[0], args[1], callback, outer]);
        if (result is not Cons { Head: TupleTerm { Items: [Atom { Name: RecursiveMap }, MapTerm map, var copy] }, Tail: var tail }
            || !map.Equals(copy) || !tail.Equals(outer)
            || map.Entries is not [{ Key: var bound, Value: FunctionTerm closure }]
            || !key.Equals(bound) || closure.Environment is not [FunctionTerm first, var second, var third]
            || first.ExternalIdentity != callback.ExternalIdentity || !second.Equals(outer) || !third.Equals(value)
            || closure.LocalIdentity is not { Name: Atom name } identity)
            throw new InvalidDataException(DirectCheckNames.Mismatch + test.Probe.Key);

        ValueTask<Term> Invoke(string function, params Term[] arguments)
            => context.Runtime.Modules.Call(
                context,
                UtilityCheckNames.Environment,
                function,
                arguments
            );

        return Tuple(
            name,
            I(identity.Index),
            identity.Unique,
            I(closure.Arity),
            await Invoke(Get, key, result),
            await Invoke(Lookup, key, result),
            await Invoke(KeyList, result),
            await Invoke(Size, result),
            await Invoke(Delete, key, result)
        );
    }

    internal static async ValueTask<Pid> Server(ProcessContext context)
    {
        var pid = await context.Runtime.Modules.Call(
            context,
            DirectCheckNames.ErlangModule,
            Get,
            [A(Names)]
        );
        if (pid is not Pid worker || !context.Runtime.IsAlive(worker))
            throw new InvalidDataException(DirectCheckNames.Mismatch + Names);

        return worker;
    }

    internal static async Task Terminated(ProcessRuntime runtime, Pid worker)
    {
        using var deadline = new CancellationTokenSource(DirectCheckNames.Timeout);
        while (runtime.IsAlive(worker))
            await Task.Delay(10, deadline.Token);
    }
}
