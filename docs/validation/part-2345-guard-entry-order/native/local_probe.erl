-module(local_probe).
-export([start/2,stop/1]).
start(normal,[Observer]) ->
    Child = spawn_link(fun() -> receive halt_probe -> ok end end),
    Observer ! {started,Child},
    {ok,Child,Observer}.
stop(Observer) ->
    Observer ! stopped,
    ok.
