-module(trace_spawn_guest).
-export([start/1,ping/1,fail/1]).

start(Parent) ->
    Parent ! ready,
    receive send -> ok end,
    Parent ! {answer,self(),?MODULE:ping(hello)},
    ok.

ping(Arg) -> echo(Arg).

echo(Arg) -> Arg.

fail(Arg) -> no_return(Arg).
no_return(Arg) -> erlang:error(Arg).
