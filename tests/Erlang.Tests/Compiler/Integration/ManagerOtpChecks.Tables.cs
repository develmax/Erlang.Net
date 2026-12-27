using M = Erlang.DirectOtpModuleNames;
using G = Erlang.Tests.GenContractNames;
using S = Erlang.Tests.LinkedOtpTestNames;
using D = Erlang.Tests.DirectOtpTestNames;
using V = Erlang.Tests.ServiceOtpTestNames;
using C = Erlang.Tests.ControlOtpTestNames;
using static Erlang.Tests.ManagerOtpTestNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static partial class ManagerOtpChecks
{
    private static async Task Delete(ProcessContext context)
    {
        var table = A(Table);

        ValueTask<Term> Action(string name, params Term[] arguments) => Call(
            context,
            M.Name_asn1ct_table,
            name,
            arguments
        );
        Require((await Action(NewReuse, table)).Equals(A(ServerOtpTestNames.Undefined)));
        Require((await Action(NewReuse, table)).Equals(A(False)));
        Require((await Action(C.Insert, table, Tuple(I(1), I(2)))).Equals(A(True)));
        Require((await Action(Lookup, table, I(1))).Equals(List(Tuple(I(1), I(2)))));
        Require((await Action(Lookup, table, new FloatTerm(1))).Equals(Nil.Value));
        Term nested = table;
        for (int i = 0; i < Depth; i++)
            nested = List(nested);
        Require((await Action(C.Delete, nested)).Equals(A(True)));
        Require((await Action(Exists, table)).Equals(A(False)));
        Require((await Action(C.New, table)).Equals(A(ServerOtpTestNames.Undefined)));
        try
        {
            await Action(C.Delete, List(new Cons(table, I(5))));
            throw new InvalidOperationException(Failure);
        }
        catch (ErlangException error)
        {
            Require(error.Reason.Equals(Tuple(A(ErlangErrorReasons.BadGenerator), I(5))));
        }
        Require((await Action(Exists, table)).Equals(A(False)));
    }

    private static async Task TableFailure(ProcessContext context)
    {
        try
        {
            await Call(
                context,
                M.Name_asn1ct_table,
                Lookup,
                A(Table),
                I(7)
            );
            throw new InvalidOperationException(Failure);
        }
        catch (ErlangException error)
        {
            Require(error.Reason.Equals(A(ErlangErrorReasons.BadArgument)));
            var stack = Cons.Items(error.StackTraceTerm).Cast<TupleTerm>().ToArray();
            Require(stack.Length == 2);
            Require(stack[0].Items[0].Equals(A(C.Ets)) && stack[0].Items[1].Equals(A(Lookup)));
            Require(stack[0].Items[2].Equals(List(A(ServerOtpTestNames.Undefined), I(7))));
            var location = List(
                Tuple(A(ErlangSourceLocationNames.File), String(LookupSource)),
                Tuple(A(ErlangSourceLocationNames.Line), I(55))
            );
            Require(stack[1].Equals(Tuple(
                A(M.Name_asn1ct_table),
                A(Lookup),
                I(2),
                location
            )));
        }
    }

    private static async Task CountAndReset(ProcessContext context)
    {
        var table = A(Table);
        var counter = A(Counter);

        ValueTask<Term> Action(string name, params Term[] arguments) => Call(
            context,
            M.Name_megaco_stats,
            name,
            [table, .. arguments]
        );
        Require((await Action(G.Init, List(counter))).Equals(A(G.Ok)));
        var whole = I(8);
        var real = new FloatTerm(8);
        Require((await Action(Increment, counter, I(4))).Equals(I(4)));
        Require((await Action(
            Increment,
            whole,
            counter,
            I(7)
        )).Equals(I(7)));
        Require((await Action(
            Increment,
            real,
            counter,
            I(2)
        )).Equals(I(2)));
        Require((await Action(Increment, real, counter)).Equals(I(3)));
        Require((await Action(GetStats, whole, counter)).Equals(Tuple(A(G.Ok), I(7))));
        Require((await Action(GetStats, real, counter)).Equals(Tuple(A(G.Ok), I(3))));
        Require((await Action(ResetStats, whole)).Equals(Tuple(A(G.Ok), List(Tuple(counter, I(7))))));
        Require((await Action(GetStats, whole, counter)).Equals(Tuple(A(G.Ok), I(0))));
        Require((await Action(GetStats, real, counter)).Equals(Tuple(A(G.Ok), I(3))));
        Require((await Action(ResetStats, counter)).Equals(Tuple(A(G.Ok), I(4))));
        Require((await Action(GetStats, counter)).Equals(Tuple(A(G.Ok), I(0))));
    }

    private static async Task Declarations(ProcessContext context)
    {
        foreach (var (module, all, optional) in Callbacks)
        {
            var callbacks = await Call(
                context,
                module,
                D.Info,
                A(D.Required)
            );
            var choices = await Call(
                context,
                module,
                D.Info,
                A(D.Optional)
            );
            var defined = Cons.Items(callbacks).ToHashSet();
            Require(defined.Count == all);
            Require(Cons.Items(choices).Count() == optional && Cons.Items(choices).All(defined.Contains));
        }
    }

    private static async Task UnconditionalError(ProcessContext context)
    {
        try
        {
            await Call(
                context,
                M.Name_wxDataObject,
                Parent,
                A(M.Name_wxDataObject)
            );
            throw new InvalidOperationException(Failure);
        }
        catch (ErlangException error)
        {
            Require(error.Reason.Equals(Tuple(A(BadType), A(M.Name_wxDataObject))));
        }
    }
}
