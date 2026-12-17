-module(entry_capture_probe).
-export([walk/1, group/1, live/1]).
walk(Key) ->
    F=fun(V,A) -> {V,A,Key} end,
    visit(Key, left, right, F, dict:new()).
visit(Key,L,R,F,D) -> {Key,F(L,R),dict:size(D)}.
group(Pairs) ->
    dict:to_list(lists:foldl(fun({K,V},A) -> dict:append(K,V,A) end,
                             dict:new(),Pairs)).
live(Key) ->
    D=dict:new(),
    F=fun(V) -> {Key,D,V} end,
    F(ok).
