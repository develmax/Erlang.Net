-module(root_exit_check).
-export([start/2,prep_stop/1,stop/1,value/0]).

start(normal,[Owner,Reason]) ->
    Root = spawn_link(fun() -> receive finish -> exit(Reason) end end),
    Owner ! {started,Root,group_leader()},
    {ok,Root,Owner}.

prep_stop(Owner) -> {prepared,Owner}.
stop({prepared,Owner}) -> Owner ! prepared, ok;
stop(Owner) -> Owner ! unprepared, ok.

check(Reason) ->
    ok = application:load({application,root_demo,[{description,"root exit"},{vsn,"1"},
        {modules,[root_exit_check]},{registered,[]},{applications,[kernel,stdlib]},
        {mod,{root_exit_check,[self(),Reason]}}]}),
    ok = application:start(root_demo),
    receive {started,Pid,Master} ->
        Ref = monitor(process,Master),
        Pid ! finish,
        receive {'DOWN',Ref,process,Master,Exit} -> Reason = Exit after 5000 -> error(master_alive) end
    after 5000 -> error(no_start) end,
    receive prepared -> ok; unprepared -> error(unprepared) after 5000 -> error(no_stop) end,
    ok = application:unload(root_demo).

value() -> check(normal),check(root_failed),passed.
