-module(collected_lookups).
-export([summary/1, query/2, query/3, notify/1]).
summary(Id) ->
    try [{Label,Key} || {Label,Key,_} <- rows(entries)] of
        Pairs -> describe(scan(Id,Pairs))
    catch exit:{empty,_} -> {missing,offline}
    end.
rows(Name) ->
    case get(Name) of
        {quit,X} -> exit(X);
        X -> X
    end.
scan(_,[]) -> none;
scan(K,[{V,K}|_]) -> V;
scan(K,[_|T]) -> scan(K,T).
describe(none) -> {missing,id};
describe({unit,local,B,C}) ->
    {yes,N} = probe(),
    T = props(local,B,C,[note]),
    {yes,[{a,local},{extra,N},{b,B}|T]};
describe({unit,A,B,C}) ->
    T = props(A,B,C,[note]),
    case lookup(A) of
        {yes,{_,N,_}} -> {yes,[{a,A},{extra,N},{b,B}|T]};
        _ -> {yes,[{a,A},{b,B}|T]}
    end.
probe() -> rows(probe_result).
lookup(A) -> rows(A).
props(_,_,C,_) -> [{c,C}].

query(K,L) when is_pid(K) andalso is_list(L) ->
    {yes,S} = summary(K),
    A = proplists:get_value(a,S),
    B = proplists:get_value(b,S),
    C = proplists:get_value(c,S,unset),
    case L of
        [] -> query(A,B,C);
        _ -> answer(A,B,C,L)
    end;
query(A,B) when is_integer(B) -> query(A,B,unset).
query(A,B,C) when is_integer(B), is_atom(C) -> answer(A,B,C);
query(A,B,L) when is_integer(B) andalso is_list(L) -> answer(A,B,unset,L).
answer(A,B,C) -> {A,B,C}.
answer(A,B,C,L) -> {A,B,C,L}.

notify({A,B}) -> notify({A,B,added});
notify({A,B,C}) ->
    Key = build([key],A,B,C),
    Target = resolve(Key),
    Ref = erlang:monitor(process,Target),
    Answer = answer(A,B,C),
    receive {'DOWN',Ref,_,_,_} -> Answer end;
notify(K) when is_pid(K) ->
    case summary(K) of
        {yes,S} ->
            A = proplists:get_value(a,S),
            B = proplists:get_value(b,S),
            C = proplists:get_value(c,S,unset),
            notify({A,B,C});
        Other -> Other
    end.
build(_,A,_,_) -> A.
resolve(A) -> A.
