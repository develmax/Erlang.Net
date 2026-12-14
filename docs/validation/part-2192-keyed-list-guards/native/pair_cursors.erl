-module(pair_cursors).
-export([rewrite/2, unchecked/1]).
rewrite(Entries,Items) ->
    Pairs = [{reduce(P),V} || {P,V} <- Entries],
    drive(compact(Pairs),Items).

reduce({K,on}) -> K;
reduce(invalid) -> erlang:error(invalid_rule);
reduce(Value) -> Value.

compact([{K,V}|T]) -> [{K,V}|runs(K,T)];
compact([]) -> [].

runs(Prev,[{K,V}|T]) ->
    if Prev =:= K -> runs(Prev,T);
       true -> [{K,V}|runs(K,T)]
    end;
runs(_,[]) -> [].

unchecked([{K,V}|T]) -> [{K,V}|runs_unchecked(K,T)];
unchecked([]) -> [].
runs_unchecked(Prev,[{K,V}|T]) ->
    if Prev =:= K -> runs_unchecked(Prev,T);
       true -> [{K,V}|runs_unchecked(K,T)]
    end;
runs_unchecked(_,[]) -> [].

drive([{Rule,Value}|T],Xs) -> drive(T,choose(Rule,Value,Xs));
drive([],Xs) -> Xs.

choose(Rule,Value,Xs) ->
    if is_atom(Rule) -> scan(Rule,Rule,Value,Xs);
       tuple_size(Rule) >= 1 -> scan(element(1,Rule),Rule,Value,Xs);
       true -> Xs
    end.

scan(Key,Rule,Value,[H|T]) ->
    if is_atom(H), H =:= Key -> finish(Key,Rule,H,Value,T);
       tuple_size(H) >= 1, element(1,H) =:= Key -> finish(Key,Rule,reduce(H),Value,T);
       true -> [H|scan(Key,Rule,Value,T)]
    end;
scan(_,_,_,[]) -> [].

finish(Key,Rule,Found,Value,T) ->
    if Rule =:= Found -> [Value|remove_one(Key,T)];
       true -> [Found|T]
    end.

remove_one(Key,T) -> lists:delete(Key,T).
