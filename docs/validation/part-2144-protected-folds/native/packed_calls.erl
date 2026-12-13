-module(packed_calls).
-compile({no_auto_import,[node/0]}).
-export([pass/3,local/3,check/2,tag/1,run/1]).
pass(A,B,C) -> L=[self(),A,B,C], dispatch(one,two,L).
local(A,B,C) -> L=[node(),A,B,C], dispatch(one,two,L).
node() -> tag.
dispatch(K,V,L) -> {K,V,L}.
check(low,N) -> 3 =< N;
check(high,N) -> 8 > N;
check(middle,N) -> 5 =< N.
tag([]) -> K=first,{K,1};
tag(on) -> K=second,{K,2}.
run(L) -> F=fun(X)->{item,X} end, lists:map(F,L).
