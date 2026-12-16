-module(handshake_rows).
-export([fold_options/2, run_fields/2, via_unchecked/1, launched/0, probe_key/1, assemble/3, read_setting/0, handshake/0, staged/2, announce/2, ping/0]).
-record(sample,{options=[],callback=none}).

fold_options([],Acc) -> Acc;
fold_options([ping=O|Os],Acc) -> fold_options(Os,[O|Acc]);
fold_options(_,_) -> rejected.

verified(Os) -> fold_options(Os,[]).
run_fields(Os,Cb) -> update_options(Os,Cb,#sample{}).
update_options(Os,Cb,S) ->
    case verified(Os) of
        L when is_list(L) -> update_callback(Cb,S#sample{options=L});
        _ -> not_options
    end.
update_callback(Cb,S) ->
    case Cb of
        {X,Y} when is_atom(X),is_atom(Y) -> fire(S#sample{callback=Cb});
        none -> fire(S);
        _ -> not_callback
    end.
fire(#sample{options=Os,callback=Cb}) -> process_options(Os), invoke(Cb).
process_options([]) -> done;
process_options([ping|Rest]) ->
    ok = ?MODULE:ping(),
    process_options(Rest).
ping() -> put(sample_ping,true), ok.
invoke(Cb) ->
    case Cb of
        none -> skipped;
        {X,Y} -> erlang:apply(X,Y,[])
    end.
via_unchecked(X) -> fire_unchecked(#sample{callback=X}).
fire_unchecked(#sample{callback=Cb}) -> invoke_unchecked(Cb).
invoke_unchecked(Cb) ->
    case Cb of
        none -> skipped;
        {X,Y} -> erlang:apply(X,Y,[])
    end.

launched() ->
    case ?MODULE:probe_key(sample_process) of
        undefined ->
            V = ?MODULE:assemble(group,entry,[self(),?MODULE:probe_key(sample_argument)]),
            finish_launch(V);
        V -> {existing,V}
    end.
probe_key(K) -> get(K).
assemble(G,K,L) -> {G,K,L}.
finish_launch(V) -> {created,V}.

record_problem(I) -> put(sample_problem,I).
read_setting() ->
    case ?MODULE:probe_key(sample_setting) of
        {present,[[]]} -> empty;
        absent -> throw(missing);
        {present,[[X|_]|_]} ->
            record_problem({{invalid,list_to_atom(X)},{config,entry,[]}}),
            throw(invalid)
    end.

init_stage() -> ok.
segment() -> "a".
suffix_text() -> "b".
staged({input,"root:a/b"},[setting]) ->
    case get(sample_mode) of
        throw_now -> throw(inside);
        Other -> Other
    end.
announce(issued,V) -> put(sample_announced,V).
await_stage(V) ->
    receive
        {V,go} -> ready;
        {V,more} -> await_stage(V);
        {V,stop,R} -> {failed,R}
    end.
handshake() ->
    init_stage(),
    Input = "root:" ++ segment() ++ "/" ++ suffix_text(),
    try ?MODULE:staged({input,Input},[setting]) of
        V when is_atom(V) ->
            case await_stage(V) of
                ready -> ?MODULE:announce(issued,V), {accepted,V};
                {failed,R} -> record_problem({{failure,R},context}), rejected
            end
    catch
        _:R -> record_problem({{exception,R},context}), recovered
    end.