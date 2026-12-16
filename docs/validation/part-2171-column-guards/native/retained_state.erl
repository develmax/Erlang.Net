-module(retained_state).
-export([pair/2, fixed/0]).
-record(slot,{flag=empty,items=none}).
pair(Value,Items) ->
    R = #slot{flag=Value,items=original},
    {R,clear(R,Items)}.
fixed() -> clear(#slot{flag=set},[]).
clear(R,L) when R#slot.flag =:= empty andalso L =:= [] -> absent;
clear(R,[]) -> R#slot{items=none};
clear(R,L) -> R#slot{items=L}.
