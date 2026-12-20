-module(tinyapp).
-export([start/2,stop/1,value/0]).
start(_,_) -> {ok,spawn_link(fun() -> receive quit -> ok end end)}.
stop(_) -> ok.
value() ->
    Spec = {application,p1demo,[{description,"probe"},{vsn,"1"},
        {modules,[tinyapp,river,worker]},{registered,[]},
        {applications,[kernel,stdlib]},{mod,{tinyapp,[]}}]},
    ok = application:load(Spec),
    ok = application:start(p1demo),
    Result = {river:value(),worker:value()},
    ok = application:stop(p1demo),
    ok = application:unload(p1demo),
    Result.
