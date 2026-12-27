// Source continuations for OTP-29.2.1 lib/stdlib/src/lists.erl.
// SPDX-License-Identifier: Apache-2.0
namespace Erlang;

internal static class ListKeySource
{
    private const string Delete = "keydelete3";
    private const string Replace = "keyreplace3";
    private const string Store = "keystore2";

    internal static CollectionFrame Entry(string operation) => operation switch
    {
        ListModuleNames.KeyDelete => new(
            ListModuleNames.Module,
            operation,
            3,
            1393
        ),
        ListModuleNames.KeyReplace => new(
            ListModuleNames.Module,
            operation,
            4,
            1423
        ),
        ListModuleNames.KeyTake => new(
            ListModuleNames.Module,
            operation,
            3,
            1456
        ),
        ListModuleNames.KeyStore => new(
            ListModuleNames.Module,
            operation,
            4,
            1487
        ),
        _ => throw new ArgumentOutOfRangeException(nameof(operation))
    };

    internal static ErlangException InvalidTail(
        ProcessContext context,
        string operation,
        IReadOnlyList<Term> arguments,
        List<Term> prefix,
        Term tail
    )
    {
        if (operation == ListModuleNames.KeyTake)
        {
            prefix.Reverse();
            var take = new CollectionFrame(
                ListModuleNames.Module,
                operation,
                4,
                1459
            );

            return take.Clause(context, [arguments[0], arguments[1], tail, Cons.From(prefix)]);
        }

        var (name, line, caller) = operation switch
        {
            ListModuleNames.KeyDelete => (Delete, 1396, 1398),
            ListModuleNames.KeyReplace => (Replace, 1426, 1429),
            ListModuleNames.KeyStore => (Store, 1490, 1493),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
        var values = arguments.ToArray();
        values[2] = tail;
        // Consecutive recursive calls return to the same list constructor.
        // The guest trace keeps one continuation if the prefix was nonempty.
        using var continuation = prefix.Count == 0
            ? null : new CollectionFrame(
                ListModuleNames.Module,
                name,
                values.Length,
                caller
            ).Enter(context);

        return new CollectionFrame(
            ListModuleNames.Module,
            name,
            values.Length,
            line
        ).Clause(context, values);
    }
}
