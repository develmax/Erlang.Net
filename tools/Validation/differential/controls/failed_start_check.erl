-module(failed_start_check).
-export([value/0,start/2,stop/1]).
start(normal,[error,Owner]) ->
    Master = group_leader(),
    Owner ! {master,Master},
    {error,refused};
start(normal,[bad,_]) -> unexpected;
start(normal,[exit,_]) -> exit(normal);
start(normal,[throw,_]) -> throw({error,thrown}).
stop(_) -> ok.

check(Mode) ->
    Args = [Mode,self()],
    MFA = {failed_start_check,start,[normal,Args]},
    ok = application:load({application,failure_demo,[{description,"start failure"},{vsn,"1"},
        {modules,[failed_start_check]},{registered,[]},{applications,[kernel,stdlib]},
        {mod,{failed_start_check,Args}}]}),
    Expected = case Mode of
        error -> {error,{refused,MFA}};
        bad -> {error,{bad_return,{MFA,unexpected}}};
        exit -> {error,{{'EXIT',normal},MFA}};
        throw -> {error,{thrown,MFA}}
    end,
    Expected = application:start(failure_demo),
    Expected = application:ensure_started(failure_demo),
    case Mode of
        error -> cleaned(),cleaned();
        _ -> ok
    end,
    ok = application:unload(failure_demo).

cleaned() ->
    receive {master,Pid} ->
        Ref = monitor(process,Pid),
        receive {'DOWN',Ref,process,Pid,_} -> ok after 3000 -> error(master_survived) end
    after 3000 -> error(no_master) end.

value() ->
    check(error),check(bad),check(exit),check(throw),passed.
