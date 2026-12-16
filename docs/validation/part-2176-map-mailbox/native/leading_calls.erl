-module(leading_calls).
-export([post/2, dispatch/2, observe/1]).
post(P,Item) when is_pid(P) ->
    P ! {posted,self(),Item},
    continue(P,25,idle).
continue(P,N,State) -> {P,N,State}.
dispatch(Key,P) ->
    P ! {self(),sent},
    complete(Key).
complete(Key) -> {done,Key}.
observe(Source) ->
    open(),
    subscribe(Source,true),
    receive {offline,Source} -> accepted() end.
open() -> put(active,opening).
subscribe(Source,Flag) -> put(active,{Source,Flag}).
accepted() -> erase(active).
