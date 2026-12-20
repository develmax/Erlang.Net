-module(root_exit_check).
-export([start/2,prep_stop/1,stop/1,value/0]).

start(normal,[Owner]) ->
    Root = spawn_link(fun() -> receive finish -> ok end end),
    Owner ! {started,Root},
    {ok,Root,Owner}.

prep_stop(Owner) -> {prepared,Owner}.
stop({prepared,Owner}) -> Owner ! prepared, ok;
stop(Owner) -> Owner ! unprepared, ok.

value() ->
    ok = application:load({application,root_demo,[{description,"root exit"},{vsn,"1"},
        {modules,[root_exit_check]},{registered,[]},{applications,[kernel,stdlib]},
        {mod,{root_exit_check,[self()]}}]}),
    ok = application:start(root_demo),
    receive {started,Pid} -> Pid ! finish after 5000 -> error(no_start) end,
    receive prepared -> passed; unprepared -> failed after 5000 -> error(no_stop) end.
