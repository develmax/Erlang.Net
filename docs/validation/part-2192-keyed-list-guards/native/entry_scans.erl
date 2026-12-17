-module(entry_scans).
-export([test/2,read/3,keep/2,all/2,flag/2,drop/2,flat/2,values/2,loose/2]).
test(K,[E|T]) ->
    if is_atom(E), E =:= K -> found;
       tuple_size(E) >= 1, element(1,E) =:= K -> found;
       true -> test(K,T)
    end;
test(_,[]) -> missing.
read(K,[E|T],D) ->
    if is_atom(E), E =:= K -> enabled;
       1 =< tuple_size(E), element(1,E) =:= K ->
           case E of {_,V}->V; _->D end;
       true -> read(K,T,D)
    end;
read(_,[],D) -> D.
keep(K,[E|T]) ->
    if is_atom(E), E =:= K -> {K,default};
       tuple_size(E) >= 1, element(1,E) =:= K -> E;
       true -> keep(K,T)
    end;
keep(_,[]) -> missing.
all(K,[E|T]) ->
    if is_atom(E), E =:= K -> [{K,default}|all(K,T)];
       tuple_size(E) >= 1, element(1,E) =:= K -> [E|all(K,T)];
       true -> all(K,T)
    end;
all(_,[]) -> [].
flag(K,[E|T]) ->
    if is_atom(E), E =:= K -> true;
       tuple_size(E) >= 1, element(1,E) =:= K ->
           case E of {_,enabled}->true; _->false end;
       true -> flag(K,T)
    end;
flag(_,[]) -> false.
drop(K,[E|T]) ->
    if is_atom(E), E =:= K -> drop(K,T);
       tuple_size(E) >= 1, element(1,E) =:= K -> drop(K,T);
       true -> [E|drop(K,T)]
    end;
drop(_,[]) -> [].
flat(K,[E|T]) ->
    if is_atom(E), E =:= K -> [default|flat(K,T)];
       tuple_size(E) >= 1, element(1,E) =:= K ->
           case E of
               {_,V} when is_list(V) -> V ++ flat(K,T);
               {_,V} -> [V|flat(K,T)];
               _ -> flat(K,T)
           end;
       true -> flat(K,T)
    end;
flat(_,[]) -> [].
values(K,[E|T]) ->
    if is_atom(E), E =:= K -> [default|values(K,T)];
       tuple_size(E) >= 1, element(1,E) =:= K ->
           case E of {_,V} -> [V|values(K,T)]; _ -> values(K,T) end;
       true -> values(K,T)
    end;
values(_,[]) -> [].
loose(K,[E|T]) ->
    if is_atom(E), E =:= K -> found;
       tuple_size(E) >= 1, element(1,E) == K -> found;
       true -> loose(K,T)
    end;
loose(_,[]) -> missing.
