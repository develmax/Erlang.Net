-module(snapshot_case).
-export([target/2,start/1]).

start(Parent) ->
    spawn(fun() -> target(Parent,on_heap) end).

target(Parent, Mode) ->
    process_flag(message_queue_data, Mode),
    Parent ! ready,
    receive N when is_integer(N) ->
        fill(N)
    end,
    garbage_collect(),
    Parent ! done,
    Entries = receive
        get -> get();
        erase -> erase();
        stop -> exit(normal)
    end,
    Parent ! done,
    hold(Parent, Entries).

fill(0) -> ok;
fill(I) -> put(I, I), fill(I - 1).

hold(Parent, Entries) ->
    receive
        minor -> garbage_collect(self(), [{type,minor}]);
        major -> garbage_collect();
        inspect -> Parent ! Entries;
        stop -> exit(normal)
    end,
    Parent ! done,
    hold(Parent, Entries).
