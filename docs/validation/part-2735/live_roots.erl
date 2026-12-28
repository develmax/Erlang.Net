-module(live_roots).
-export([run/2]).
run(N, Queue) ->
    process_flag(message_queue_data, Queue),
    put(held, #{value => {N+1, [N+2]}}),
    self() ! {pending, [N+3, N+4]},
    V = {N+5, [N+6]},
    F = capture(N+7),
    true = erlang:garbage_collect(),
    true = erlang:garbage_collect(self(), [{type,minor}]),
    true = erlang:garbage_collect(),
    #{value := {A,[B]}} = erase(held),
    {C,D} = receive {pending, [J,K]} -> {J,K} after 1000 -> error(missing) end,
    {E,[G]} = V,
    {A,B,C,D,E,G,F()}.
capture(X) ->
    Pair = {X,[X+1]},
    fun() -> Pair end.
