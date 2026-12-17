-module(guarded_effects).
-export([lookup/2,stop/1,observe/2]).
lookup(P,X) -> dispatch(P,{get,X}).
stop(P) -> dispatch(P,stop).
dispatch(P,Cmd) ->
    if is_atom(P), Cmd /= stop -> mark(P); true -> ok end,
    if is_pid(P) -> finish(P,Cmd);
       true -> case whereis(P) of
                   undefined -> {error,absent};
                   Found -> finish(Found,Cmd)
               end
    end.
mark(Name) -> put(marker,Name).
finish(P,Cmd) -> {P,Cmd}.
observe(P,Cmd) ->
    mark(before),
    if is_atom(P), Cmd /= stop -> mark(P); true -> ok end,
    {P,Cmd}.
