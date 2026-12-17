-module(guard_tail).
-export([entries/0,fallible/0,copy/3,unchecked/1,pack/3]).
-record(fd,{module,data}).
entries() ->
    count(processes(),self(),0).
count(Ps,P,N) ->
    {lists:member(P,Ps),N}.
fallible() ->
    erlang:hd(processes()).
copy(#fd{module=m}=S,#fd{module=m}=D,N) when is_integer(N),N>=0;is_atom(N) ->
    ?MODULE:pack(S,D,N).
pack(S,D,N) -> [{S,D,N}].
unchecked(N) when N < 0 -> negative;
unchecked(_) -> other.
