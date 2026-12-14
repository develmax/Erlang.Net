-module(map_inputs).
-export([partition/2, collect/2, reduce/1, step/2, unsafe/3]).
partition(Source,Choices) ->
    {Buckets,Outside} = walk(Source,#{C => [] || C <- Choices},[]),
    {[lists:reverse(map_get(C,Buckets)) || C <- Choices],lists:reverse(Outside)}.
walk([X|Xs],S,Other) ->
    if is_atom(X) ->
        case is_map_key(X,S) of
            true -> walk(Xs,put_value(X,X,S),Other);
            false -> walk(Xs,S,[X|Other])
        end;
       tuple_size(X) >= 1 ->
        K = element(1,X),
        case is_map_key(K,S) of
            true -> walk(Xs,put_value(K,X,S),Other);
            false -> walk(Xs,S,[X|Other])
        end;
       true -> walk(Xs,S,[X|Other])
    end;
walk([],S,Other) -> {S,Other}.
put_value(K,V,M) -> M#{K := [V|map_get(K,M)]}.
unsafe(K,V,M) -> M#{K := [V|map_get(K,M)]}.
collect([X|Xs],A) ->
    if is_atom(X) -> collect(Xs,remember(X,A));
       tuple_size(X) >= 1 -> collect(Xs,remember(element(1,X),A));
       true -> collect(Xs,A)
    end;
collect([],A) -> A.
remember(K,A) -> [K|A].
reduce(Items) ->
    lists:foldr(fun({K,V},A) -> A#{K=>V};
                   (E,A) when 1 =< tuple_size(E) -> maps:remove(element(1,E),A);
                   (K,A) when is_atom(K) -> A#{K=>present};
                   (_,A) -> A
                end, #{}, Items).
step({K,V},A) -> A#{K=>V};
step(E,A) when 1 =< tuple_size(E) -> maps:remove(element(1,E),A);
step(K,A) when is_atom(K) -> A#{K=>present};
step(_,A) -> A.
