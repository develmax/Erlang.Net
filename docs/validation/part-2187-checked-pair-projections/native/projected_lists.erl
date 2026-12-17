-module(projected_lists).
-export([dispatch/6, examine/2, info/1, notify/2]).
-record(spec,{field,types,start}).
info(invalid) -> unknown;
info({F,T,S}) -> #spec{field=F,types=T,start=S}.
notify(check,[_,_]) -> {ok,0};
notify(item,[_,_,_,_]) -> {ok,0};
notify(stop,_) -> stopped;
notify(_,L) -> {sent,L}.

dispatch(A,I,1,C,F,_R) ->
    P = prepare(A,I,8,C),
    put(last,P),
    ?MODULE:notify(F,[A,1,I,C]);
dispatch(A,I,2,C,F,R) ->
    P = prepare(A,I,9,C),
    put(last,P),
    case ?MODULE:notify(R,[I,P]) of
        {ok,0} -> ?MODULE:notify(F,[A,2,I,C]);
        E -> E
    end;
dispatch(A,I,3,C,F,_R) ->
    case ?MODULE:notify(F,[A,3,I,C]) of
        {ok,0} ->
            #spec{types=T} = ?MODULE:info(A),
            K = case keys(T,I) of
                    [H] -> H;
                    L -> list_to_tuple(L)
                end,
            drop({A,K}), {done,0};
        E -> E
    end;
dispatch(A,I,V,C,F,R) ->
    prepare(A,I,C,R), ?MODULE:notify(F,[A,V,I,C]).
prepare(A,I,C,R) -> {A,I,C,R}.
keys([],I) -> I;
keys(T,I) -> T ++ I.
drop(V) -> put(last,V).

examine(Id,Row) ->
    K = element(1,Row),
    #spec{field=P,types=T,start=B} = ?MODULE:info(K),
    if is_integer(P) ->
            New = build(Row,B),
            V = element(P,New),
            D = if B == 0 -> 7;
                   true -> 1 + B - length(T)
                end,
            handle(K,Id,New,Row,D,P,V);
       true -> skip
    end.
build({_,L},_) -> list_to_tuple(L).
handle(A,I,N,R,D,P,42) ->
    case lists:member(unset,tuple_to_list(N)) of
        true -> skip;
        false ->
            prepare(A,I,P,10),
            X = update([{P,10}],D,R),
            drop(X),
            skip
    end;
handle(_,_,_,_,_,_,_) -> skip.
update(V,D,R) -> {V,D,R}.
