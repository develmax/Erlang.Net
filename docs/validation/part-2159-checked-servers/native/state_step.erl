-module(state_step).
-export([apply_step/2,unchecked/2,check/1]).
-record(cell,{x,data}).
check(fail) -> bad;
check(_) -> ok.
apply_step(#{check:=_}=Args,#cell{}=State) -> step(Args,State).
step(#{x:=X},#cell{x=X}=S) -> {changed,S};
step(#{x:=N},#cell{data=D}=S) when map_size(D) =:= 0 ->
    ok = state_step:check(N),
    {changed,S#cell{x=N}};
step(#{},#cell{}) -> rejected.
unchecked(#{x:=X},#cell{x=X}=S) -> {changed,S};
unchecked(#{x:=N},#cell{data=D}=S) when map_size(D) =:= 0 ->
    ok = state_step:check(N),
    {changed,S#cell{x=N}};
unchecked(#{},#cell{}) -> rejected.
