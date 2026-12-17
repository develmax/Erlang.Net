namespace Erlang.Tests;

internal static class BeamSavedConsRecordFieldsChecks
{
    internal const string TestName = "compiler/beam/types-saved-cons-fields-through-a-join-and-trim";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_saved_cons_record_fields).
            -export([probe/0, fields/3, mixed/3, replaced/3]).

            -record(subject,{items}).
            fields(#subject{items=[H|T]},X,B) ->
                L = case B of true -> [H|T]; false -> [X|T] end,
                V = id(X), {hd(L),tl(L),V}.
            mixed(#subject{items=[H|T]},X,B) ->
                L = case B of true -> [H|T]; false -> X end,
                V = id(X), case L of [A|Rest] -> {A,Rest,V}; _ -> no end.
            replaced(#subject{items=[H|T]},X,B) ->
                L = case B of true -> [H|T]; false -> [] end,
                {L,id(X),T}.
            id(X) -> X.

            probe() ->
                R = {subject,[a,b]}, {a,[b],x} = fields(R,x,true), {x,[b],x} = fields(R,x,false),
                no = mixed(R,no,false), {c,t,[c|t]} = mixed(R,[c|t],false),
                {[],x,[b]} = replaced(R,x,false), {'EXIT',{function_clause,_}} = (catch fields({subject,[]},x,true)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_saved_cons_record_fields",
            source,
            "cb319c2dcaa6fd34423df946424996b5b836ab4d2d02d7d94e25c4c70b174f35"
        );
    }
}
