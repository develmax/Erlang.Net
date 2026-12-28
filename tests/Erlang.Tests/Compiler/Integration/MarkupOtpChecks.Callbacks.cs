using M = Erlang.DirectOtpModuleNames;
using S = Erlang.Tests.ServiceOtpTestNames;
using static Erlang.Tests.MarkupOtpTestNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static partial class MarkupOtpChecks
{
    private static async Task VerifyStreaming(ProcessContext context)
    {
        var identity = new ExternalFunctionIdentity(A(ErlangModule), A(Read), 1);
        var callback = context.Runtime.Functions.External(context.Runtime, identity);
        var done = List(A(Done));
        var state = List(Tuple(String("one"), List(Tuple(A(Leaf), done))));
        var content = await Library(context, ExpandContent, List(Tuple(callback, state)));
        Require(content.Equals(await Library(context, ExpandContent, List(A(Leaf), String("one")))));
        var first = Tuple(A(Key), I(42));
        var last = Tuple(A(Item), String("x"));
        var attributes = List(Tuple(first, List(Tuple(last, done))));
        var expanded = await Library(context, ExpandAttributes, List(Tuple(callback, attributes)));
        Require(expanded.Equals(await Library(context, ExpandAttributes, List(last, first))));
        var malformed = List(Tuple(callback, List(A(Invalid))));
        await FailureTrace(Library(context, ExpandContent, malformed), Tuple(A(ErlangErrorReasons.CaseClause), A(Invalid)));
    }

    private static Term NodeName(Term node) => node switch
    {
        TupleTerm { Items: [Atom { Name: XmlElement }, var name, ..] } => name,
        TupleTerm { Items: [Atom { Name: XmlText }, _, _, _, var text, _] } => text,
        _ => throw new InvalidOperationException(Failure)
    };

    private static ValueTask<Term> Tree(ProcessContext context)
        => Library(context, ExpandElement, Tuple(A(Item), List(String("Hi"), A(Leaf))));

    private static async Task VerifyVisitors(ProcessContext context)
    {
        var tree = await Tree(context);
        var visited = new List<Term>();
        var identity = new FunctionTerm(1, (_, args) =>
        {
            visited.Add(NodeName(args[0]));

            return ValueTask.FromResult(args[0]);
        });
        var mapped = await Library(
            context,
            MapXml,
            identity,
            tree
        );
        Require(mapped.Equals(tree) && visited.SequenceEqual(new Term[] { A(Item), String("Hi"), A(Leaf) }));
        var accumulate = new FunctionTerm(2, (_, args) => ValueTask.FromResult<Term>(new Cons(NodeName(args[0]), args[1])));
        var folded = await Library(
            context,
            FoldXml,
            accumulate,
            Nil.Value,
            tree
        );
        Require(folded.Equals(List(A(Leaf), String("Hi"), A(Item))));
    }

    private static async Task VerifyUpdatedTree(ProcessContext context)
    {
        var tree = await Tree(context);
        var updated = await Library(context, ExpandElement, Tuple(A(Marker), List(A(Leaf), String("new"))));
        var transform = new FunctionTerm(
            2,
            (_, args) =>
        {
            Term label = NodeName(args[0]);
            Term result = label.Equals(A(Item)) ? updated : args[0];

            return ValueTask.FromResult<Term>(Tuple(result, new Cons(label, args[1])));
        }
        );
        var pair = await Library(
            context,
            MapFoldXml,
            transform,
            Nil.Value,
            tree
        );
        Require(pair.Equals(Tuple(updated, List(String("new"), A(Leaf), A(Item)))));
    }

    private static async Task VerifyCallFailures(ProcessContext context)
    {
        var bad = A(Invalid);
        var reason = Tuple(A(ErlangErrorReasons.BadFunction), bad);
        var direct = await FailureTrace(Library(
            context,
            MapXml,
            bad,
            A(Item)
        ), reason);
        var tail = Frame(
            M.Name_xmerl_lib,
            MapXml,
            I(2),
            MapTailLine
        );
        Require(direct.Equals(List(tail)));
        var tree = await Tree(context);
        var nested = await FailureTrace(Library(
            context,
            MapXml,
            bad,
            tree
        ), reason);
        var continued = Frame(
            M.Name_xmerl_lib,
            MapXml,
            I(2),
            MapBodyLine
        );
        Require(nested.Equals(List(continued, continued)));
        var list = await FailureTrace(Library(
            context,
            MapXml,
            bad,
            List(A(Item))
        ), reason);
        Require(list is Cons { Head: var first, Tail: Cons { Head: TupleTerm { Items: [Atom { Name: Lists }, Atom { Name: ListMap }, _, _] } } } && first.Equals(tail));
        var wrongArity = new FunctionTerm(2, (_, _) => throw new InvalidOperationException(Failure));
        var invalidCall = Tuple(A(ErlangErrorReasons.BadArity), Tuple(wrongArity, List(A(Item))));
        var arityTrace = await FailureTrace(Library(
            context,
            MapXml,
            wrongArity,
            A(Item)
        ), invalidCall);
        Require(arityTrace.Equals(List(tail)));
    }

    private static async Task VerifyLifetime(ProcessContext context)
    {
        var data = Cons.From(Enumerable.Range(0, Iterations).Select(index => Tuple(I(index), String("value"))));
        int calls = 0;
        var transform = new FunctionTerm(
            2,
            async (_, args) =>
        {
            var value = (TupleTerm)args[0];
            var previous = (Integer)args[1];
            if ((calls & 31) == 0)
                await Task.Yield();
            Require(previous.Value == calls && value.Items[0].Equals(I(calls)));
            calls++;

            return Tuple(value, I(calls));
        }
        );
        var result = await Library(
            context,
            MapFoldXml,
            transform,
            I(0),
            data
        );
        Require(calls == Iterations && result.Equals(Tuple(data, I(Iterations))));
    }
}
