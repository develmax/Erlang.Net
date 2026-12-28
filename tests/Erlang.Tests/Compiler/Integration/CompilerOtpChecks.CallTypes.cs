using C = Erlang.Tests.CallTypeOtpTestNames;
using T = Erlang.Tests.TypeOtpTestNames;
using M = Erlang.DirectOtpModuleNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static partial class CompilerOtpChecks
{
    private static void RegisterCallTypes(Action<string, Func<Task>> test)
    {
        test(C.Integers, () => Run(VerifyBounds));
        test(C.Signed, () => Run(VerifyDivisor));
        test(C.Short, () => Run(VerifyShortList));
        test(C.Improper, () => Run(VerifyImproper));
        test(C.Index, () => Run(VerifyIndexLimit));
        test(C.Predicate, () => Run(VerifyPredicate));
        test(C.Record, () => Run(VerifyRecordSet));
        test(C.Projection, () => Run(VerifyZip));
        test(C.Update, () => Run(VerifyUpdate));
    }

    private static Term RangeType(int low, int high) => Tuple(A(T.IntegerType), Tuple(I(low), I(high)));

    private static Term Atoms(params string[] names) => Tuple(A(T.AtomType), List(names.Select(name => (Term)A(name)).ToArray()));

    private static Term ListType(string tag, Term item) => Tuple(A(tag), item, A(T.NilType));

    private static async Task<Term> Inferred(
        ProcessContext context,
        string owner,
        string name,
        params Term[] arguments
    )
    {
        var result = await Call(
            context,
            M.Name_beam_call_types,
            C.Types,
            A(owner),
            A(name),
            List(arguments)
        );
        if (result is not TupleTerm { Items: [var inferred, _, Atom { Name: False }] })
            throw new InvalidOperationException(CompilerOtpTestNames.Failure);

        return inferred;
    }

    private static async Task VerifyBounds(ProcessContext context)
    {
        var sum = await Call(
            context,
            M.Name_beam_call_types,
            C.Arithmetic,
            Tuple(A(SsaOtpTestNames.Bif), A(SsaOtpTestNames.Add)),
            List(RangeType(3, 7), RangeType(1, 1))
        );
        Require(sum.Equals(RangeType(4, 8)));
    }

    private static async Task VerifyDivisor(ProcessContext context)
    {
        foreach (int divisor in new[] { -2, -1, 0, 1 })
        {
            var decision = await Call(
                context,
                M.Name_beam_call_types,
                C.Succeeds,
                A(C.Erlang),
                A(C.Divide),
                List(RangeType(3, 7), RangeType(divisor, divisor))
            );
            Require(decision.Equals(A(divisor is -1 or 0 ? C.Maybe : C.Yes)));
        }
    }

    private static async Task VerifyShortList(ProcessContext context)
    {
        for (int size = 0; size <= C.MaximumRequest + 1; size++)
        {
            var args = Enumerable.Repeat<Term>(A(T.Any), size).ToArray();
            var result = await Inferred(
                context,
                C.Erlang,
                C.Spawn,
                args
            );
            Require(result.Equals(A(size is >= 1 and <= C.MaximumRequest ? C.Reference : T.Any)));
        }
    }

    private static async Task VerifyImproper(ProcessContext context)
    {
        var improper = new Cons(A(T.Any), A(T.Bad));
        try
        {
            await Call(
                context,
                M.Name_beam_call_types,
                C.Types,
                A(C.Erlang),
                A(C.Spawn),
                improper
            );
            throw new InvalidOperationException(CompilerOtpTestNames.Failure);
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == ErlangExceptionClasses.Error && error.Reason.Equals(A(ErlangErrorReasons.BadArgument)));
            Require(error.StackTraceTerm is Cons);
        }
    }

    private static async Task VerifyIndexLimit(ProcessContext context)
    {
        foreach (int index in new[] { -1, 0, C.UpperIndex, C.UpperIndex + 1 })
        {
            var result = await Inferred(
                context,
                T.Lists,
                C.Find,
                RangeType(1, 1),
                RangeType(index, index),
                ListType(T.ListType, RangeType(3, 7))
            );
            if (index is < 0 or > C.UpperIndex)
                Require(result.Equals(Atoms(False)));
            else
                Require(result is TupleTerm { Items: [Atom { Name: C.UnionType }, _, _, _, TupleTerm { Items: [_, Integer size, _, _] }, _, _] }
                    && size.Value == index);
        }
    }

    private static async Task VerifyPredicate(ProcessContext context)
    {
        foreach (var (input, expected) in new[]
        {
            (Atoms(C.Left), Atoms(False)),
            (Atoms(True), Atoms(True)),
            (Atoms(C.Left, True), Atoms(False, True))
        })
        {
            var result = await Inferred(
                context,
                C.Erlang,
                C.BoolTest,
                input
            );
            Require(result.Equals(expected));
        }
    }

    private static async Task VerifyRecordSet(ProcessContext context)
    {
        static Term Record(string label) => Tuple(A(T.RecordType), Tuple(A(C.Owner), A(label)), new MapTerm([]));
        var combined = await Call(
            context,
            M.Name_beam_types,
            T.Join,
            Record(C.Left),
            Record(C.Right)
        );
        var result = await Inferred(
            context,
            C.Erlang,
            C.RecordTest,
            combined,
            Atoms(C.Owner),
            Atoms(C.Left)
        );
        Require(result.Equals(Atoms(False, True)));
    }

    private static async Task VerifyZip(ProcessContext context)
    {
        Term element = RangeType(3, 7);
        Term pair = Tuple(
            A(T.TupleType),
            I(2),
            A(True),
            new MapTerm([new(I(1), element), new(I(2), element)])
        );
        foreach (string kind in new[] { T.ListType, C.ConsType })
        {
            var result = await Inferred(
                context,
                T.Lists,
                C.Zip,
                ListType(kind, element),
                ListType(T.ListType, element)
            );
            Require(result.Equals(ListType(kind, pair)));
        }
    }

    private static async Task VerifyUpdate(ProcessContext context)
    {
        Term one = RangeType(1, 1);
        var fields = new MapTerm([new(I(1), one)]);
        Term tuple = Tuple(
            A(T.TupleType),
            I(7),
            A(True),
            fields
        );
        var result = await Inferred(
            context,
            C.Erlang,
            C.Set,
            RangeType(3, 7),
            tuple,
            one
        );
        Require(result is TupleTerm { Items: [Atom { Name: T.TupleType }, Integer size, Atom { Name: True }, MapTerm empty] }
            && size.Value == 7 && empty.Entries.Count == 0);
        Require(fields.Get(I(1)).Equals(one));
    }
}
