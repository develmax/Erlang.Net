-module(memory_case).
-export([target/2]).

target(Parent, Mode) ->
    process_flag(message_queue_data, Mode),
    garbage_collect(),
    Parent ! ready,
    loop(Parent, 0).

loop(Parent, Last) ->
    Next = receive
        register -> register(memory_probe, self()), Last;
        unregister -> unregister(memory_probe), Last;
        collect -> garbage_collect(), Last;
        drain -> drain(5), garbage_collect(), Last;
        I when is_integer(I), I =< -1000 ->
            process_flag(save_calls, -1000 - I), Last;
        I when is_integer(I), I < 0 ->
            store(Last + 1, -I), -I;
        replace -> store(1, Last), Last;
        clear -> clear(Last), Last;
        erase -> erase(), Last;
        stop -> exit(normal)
    end,
    Parent ! done,
    loop(Parent, Next).

store(I,N) when I > N -> ok;
store(I,N) -> put(I,I), store(I + 1,N).

clear(0) -> ok;
clear(I) -> erase(257 - I), clear(I - 1).

drain(0) -> ok;
drain(N) -> receive _ -> drain(N - 1) after 3000 -> exit(drain) end.
