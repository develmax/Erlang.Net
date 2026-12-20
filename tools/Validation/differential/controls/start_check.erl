-module(start_check).
-export([start/2,stop/1,value/0]).
start(normal,[Observer]) ->
    Observer ! {starting,self()},
    receive proceed -> {ok,spawn_link(fun() -> receive done -> ok end end)} end.
stop(_) -> ok.
value() ->
    Observer = self(),
    ok = application:load({application,pending_demo,[{description,"pending"},{vsn,"1"},
        {modules,[start_check]},{registered,[]},{applications,[kernel,stdlib]},
        {mod,{start_check,[Observer]}}]}),
    ok = application:load({application,dependent_demo,[{description,"dependent"},{vsn,"1"},
        {modules,[]},{registered,[]},{applications,[kernel,stdlib,pending_demo]}]}),
    spawn(fun() -> Observer ! {result,application:start(pending_demo)} end),
    receive {starting,Starter} ->
        Early = application:start(dependent_demo),
        spawn(fun() -> Observer ! {early_stop,application:stop(pending_demo)} end),
        receive {early_stop,{error,{not_started,pending_demo}}} -> ok
        after 3000 -> Starter ! proceed, error(blocked_stop) end,
        Starter ! proceed,
        {error,{not_started,pending_demo}} = Early
    after 5000 -> error(no_start) end,
    receive {result,ok} -> ok after 5000 -> error(no_result) end,
    ok = application:start(dependent_demo),
    ok = application:stop(dependent_demo),
    ok = application:stop(pending_demo),
    ok = application:unload(dependent_demo),
    ok = application:unload(pending_demo),
    passed.
