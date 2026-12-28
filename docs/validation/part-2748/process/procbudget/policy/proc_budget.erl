-module(proc_budget).
-export([enter/3,wake/1]).

enter(P,M,Bin)->
    case Bin of
        none -> ok;
        _ -> undefined=put(0,Bin)
    end,
    P ! ready,
    receive go->ok after 5000->error(no_go) end,
    case M of
        erlang -> erlang:hibernate(?MODULE,wake,[P]);
        proc_lib -> proc_lib:hibernate(?MODULE,wake,[P])
    end.

wake(P)->
    P ! awake,
    receive wake -> ok after 5000 -> error(wake) end,
    receive release -> ok after 5000 -> error(release) end.
