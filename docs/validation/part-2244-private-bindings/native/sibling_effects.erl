-module(sibling_effects).
-export([run/1,conflict/1]).
run(In) ->
    fun() -> V = case get(setting) of undefined -> first; Active -> Active end, put(one,{V,In}) end(),
    fun() -> V = case get(setting) of undefined -> second; Active -> Active end, put(two,{V,In}) end(),
    {get(one),get(two)}.
conflict(V) ->
    fun() -> V = a, put(result,V) end(),
    fun() -> V = b, put(result,V) end(),
    V.
