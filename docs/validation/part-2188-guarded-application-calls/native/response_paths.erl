-module(response_paths).
-export([recover/1,accept/2,select/1,inspect/1,allow/2,apply_pair/2,read/1,read/2,wrap/1,relay/2,consume/1]).
read(X) -> X.
read(A,B) when is_boolean(B) -> A;
read(_, [X]) -> X;
read(_,X) -> X.
wrap(X) -> {wrapped,X}.
consume(X) -> X.
relay(X,Y) -> {X,Y}.
recover(X) ->
    case read(X) of
        yes -> {done,wrap(X)};
        {bad,{exists,V}} -> {done,V};
        Other -> Other
    end.
accept(X,Y) ->
    case read(X,Y) of
        yes -> yes;
        {bad,{duplicate,X}} -> yes;
        Other -> Other
    end.
inspect(X) when is_atom(X) ->
    case ?MODULE:read(X) of
        absent -> absent;
        V -> case ?MODULE:wrap(V) of
                 {Root,_} -> {done,Root};
                 no -> absent
             end
    end.
select(P) when is_pid(P) ->
    case process_info(P,group_leader) of
        {group_leader,G} -> ?MODULE:consume(G);
        undefined -> undefined
    end;
select(A) when is_atom(A) -> ?MODULE:consume(A).
allow(A,B) ->
    case B of
        true -> ok;
        false -> ok;
        Bad -> exit({wrong,{?MODULE,allow,[A,Bad]}})
    end,
    case ?MODULE:read(A,B) of
        remote -> ?MODULE:relay(A,B);
        {remote,only} -> ?MODULE:relay(A,B);
        Local -> Local
    end.
apply_pair(X,Y) when is_list(X),is_list(Y) ->
    case ?MODULE:read(X,Y) of
        ok -> ok;
        {bad,V} -> erlang:error({invalid,V},[X,Y])
    end.
