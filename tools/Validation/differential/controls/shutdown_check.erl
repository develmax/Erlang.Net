-module(shutdown_check).
-export([start/2,prep_stop/1,stop/1,value/0]).

start(normal,[Observer]) ->
    Root = spawn_link(fun() -> receive finish -> ok end end),
    Worker = spawn(fun() -> receive finish -> ok end end),
    Observer ! {children,Root,Worker},
    {ok,Root,{Observer,Root}}.

prep_stop(_) -> error(preparation_failed).
stop({Observer,Root}) ->
    Observer ! {stopped,is_process_alive(Root)},
    error(stop_failed).

value() ->
    ok = application:load({application,shutdown_demo,[{description,"cleanup"},{vsn,"1"},
        {modules,[shutdown_check]},{registered,[]},{applications,[kernel,stdlib]},
        {mod,{shutdown_check,[self()]}}]}),
    ok = application:start(shutdown_demo),
    receive {children,Root,Worker} ->
        true = is_process_alive(Root),
        true = is_process_alive(Worker),
        Ref = monitor(process,Worker),
        ok = application:stop(shutdown_demo),
        receive {stopped,false} -> ok after 5000 -> error(no_stop) end,
        receive {'DOWN',Ref,process,Worker,killed} -> ok after 5000 -> error(worker_alive) end
    after 5000 -> error(no_start) end,
    ok = application:unload(shutdown_demo),
    passed.
