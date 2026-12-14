-module(partition_rows).
-export([split/3,other/3,chosen/1,checked/1,route/1,empty/1]).
split([{code,_}=H|T],A,B) -> split(T,[H|A],B);
split([H|T],A,B) ->
    case lists:member(H,[blue,red]) of
        true -> split(T,[H|A],B);
        false -> split(T,A,[H|B])
    end;
split([],A,B) -> {A,lists:reverse(B)}.
other([H|T],A,B) ->
    case lists:member(H,[blue,red]) of
        true -> other(T,[H|A],B);
        false -> other(T,[H|A],B)
    end;
other([],A,B) -> {A,lists:reverse(B)}.
chosen({entry,zulu,_}) -> true;
chosen({entry,alpha,_}) -> true;
chosen(_) -> false.
checked({entry,zulu,z}) -> true;
checked({entry,alpha,_}) -> true;
checked(_) -> false.
route(Input) ->
    {A,B}=split(Input,[],[]),
    case pairs(value,B) of
        Items when is_list(Items) -> result(Items,A);
        absent -> {none,[]}
    end.
pairs(_,[]) -> absent;
pairs(Key,Values) -> [{Key,Values}].
result(X,Y) -> {X,Y}.
empty(Input) ->
    {A,B}=split(Input,[],[]),
    case dynamic(value,B) of
        Items when is_list(Items) -> result(Items,A);
        absent -> {none,[]}
    end.
dynamic(_,[]) -> absent;
dynamic(_,[X|_]) -> X.
