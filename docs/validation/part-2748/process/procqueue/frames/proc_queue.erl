-module(proc_queue).
-export([prepare/5,wake/1]).

prepare(Parent,Module,Delivery,Seed,N) ->
    case Seed of
        keep -> undefined=put(0,{self(),N});
        none -> ok
    end,
    true=erlang:garbage_collect(),
    minor(N),
    Parent ! ready,
    receive start -> ok after 12000 -> error(no_start) end,
    case Delivery of
        queued ->
            self() ! wake,
            self() ! sentinel;
        later -> ok
    end,
    case Module of
        proc_lib -> proc_lib:hibernate(?MODULE,wake,[Parent]);
        erlang -> erlang:hibernate(?MODULE,wake,[Parent])
    end.

minor(0) -> ok;
minor(N) ->
    true=erlang:garbage_collect(self(),[{type,minor}]),
    minor(N-1).

-ifdef(ZERO).
wake(Parent) ->
    Parent ! awake,
    receive release -> ok after 12000 -> error(no_release) end,
    receive wake -> ok after 12000 -> error(no_wake) end,
    receive sentinel -> ok after 12000 -> error(no_sentinel) end,
    ok.
-else.
wake(Parent) ->
    Parent ! awake,
    receive release -> ok after 12000 -> error(no_release) end,
    receive wake -> ok after 12000 -> error(no_wake) end,
    receive sentinel -> ok after 12000 -> error(no_sentinel) end,
    Parent ! {done,self(),get(0)},
    ok.
-endif.
