using Erlang;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamSharedCheckedEntryRecordChecks
{
    internal const string TestName = "compiler/beam/shares-record-fields-across-an-exclusive-literal-retry";
    private const string Fixture = "beam_shared_checked_entry_record.erl";
    private const string WrongValue = "The shared checked projections changed the arguments or record failure.";
    private const string Source = """
        -module(beam_shared_checked_entry_record).
        -export([run/2, observed/0]).
        -record(event, {kind, node, data}).

        run(#event{kind = start, node = Node, data = Data}, State) ->
            erlang:put(first, [Data, Node]),
            erlang:put(second, {Node, Data}),
            {ok, State};
        run(#event{kind = Kind, node = Node, data = Data}, State) ->
            erlang:put(first, other),
            erlang:put(second, [Kind, Node, Data]),
            {ok, State}.

        observed() -> {erlang:get(first), erlang:get(second)}.
        """;

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_shared_checked_entry_record).
            -export([probe/0, read/2, checked/2]).
            -record(event,{kind,node,data}).

            read(#event{kind=start,node=N,data=D},State) -> save(N), {start,N,D,State};
            read(#event{kind=stop,node=N,data=D},State) -> save(D), {stop,D,N,State};
            read(#event{kind=K,node=N},State) -> {K,State,N}.
            checked(E,Which) ->
                V = case Which of node -> E#event.node; data -> E#event.data end,
                {save(V),E#event.kind}.
            save(V) -> put(value,V).

            probe() ->
                {start,n,d,s} = read({event,start,n,d},s), n = get(value),
                {stop,d,n,s} = read({event,stop,n,d},s), d = get(value),
                {other,s,n} = read({event,other,n,d},s),
                {d,k} = checked({event,k,v,d},node), v = erase(value),
                {'EXIT',{{badrecord,bad},_}} = catch checked(bad,data),
                {'EXIT',{function_clause,_}} = catch read({event,k,n},s),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_shared_checked_entry_record",
            source,
            "a749372552254409d85dbc3459d48e4f607260504287b541272cd49a0087c266"
        );
    }

    private static async Task CheckExistingCases()
    {
        BeamModule module = BeamModule.Prepare(CodeGeneration.CompileBeamModule(Source, Fixture));
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term tag = Term.A("event");
            Term start = Term.A("start");
            Term other = Term.A("other");
            Term node = Term.A("node");
            Term data = Term.A("data");
            Term state = Term.A("state");
            Term expected = Term.Tuple(Term.A("ok"), state);
            if (!expected.Equals(await module.Invoke(
                context,
                "run",
                Term.Tuple(
                    tag,
                    start,
                    node,
                    data
                ),
                state
            )) || !Term.Tuple(Term.List(data, node), Term.Tuple(node, data))
                .Equals(await module.Invoke(context, "observed"))
                || !expected.Equals(await module.Invoke(
                    context,
                    "run",
                    Term.Tuple(
                        tag,
                        other,
                        node,
                        data
                    ),
                    state
                )) || !Term.Tuple(other, Term.List(other, node, data))
                    .Equals(await module.Invoke(context, "observed")))
            {
                throw new InvalidOperationException(WrongValue);
            }

            try
            {
                _ = await module.Invoke(
                    context,
                    "run",
                    Term.Tuple(tag, start, node),
                    state
                );
            }
            catch (ErlangException error) when (error.Reason.Equals(Term.A("function_clause")))
            {
                return Nil.Value;
            }

            throw new InvalidOperationException(WrongValue);
        });
    }

}
