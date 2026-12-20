-module(lifecycle).
-export([start/2, stop/1, value/0]).

start(normal, [Observer]) ->
    Root = spawn_link(fun() -> receive finish -> ok end end),
    Observer ! {started,Root},
    {ok,Root,{Observer,Root}}.

stop({Observer,Root}) ->
    Observer ! {stopped,is_process_alive(Root)},
    ok.

value() ->
    Spec = {application,observer_check,
            [{description,"controller check"},{vsn,"1"},
             {modules,[lifecycle]},{registered,[]},{applications,[kernel,stdlib]},
             {mod,{lifecycle,[self()]}}]},
    ok = application:load(Spec),
    {error,{already_loaded,Spec}} = application:load(Spec),
    ok = application:start(observer_check),
    receive {started,P} -> true = is_process_alive(P) after 3000 -> error(no_start) end,
    {error,{already_started,observer_check}} = application:start(observer_check),
    {error,{running,observer_check}} = application:unload(observer_check),
    ok = application:stop(observer_check),
    receive {stopped,false} -> ok after 3000 -> error(no_stop) end,
    {error,{not_started,observer_check}} = application:stop(observer_check),
    ok = application:unload(observer_check),
    {error,{not_loaded,observer_check}} = application:unload(observer_check),
    passed.
