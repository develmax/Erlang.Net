-module(capture_wait).
-export([watch/2]).
watch(P,V) ->
    process_flag(trap_exit,true),
    receive after 1 -> ok end,
    group_leader(whereis(user),self()),
    W = spawn_link(fun() -> send(P,V) end),
    receive { 'EXIT', W, _ } -> ok
    after 2000 ->
        exit(W,kill),
        put(expired,true),
        put(seen,false)
    end,
    P ! {finished,job,self()}.
send(P,V) -> P ! {started,V}.
