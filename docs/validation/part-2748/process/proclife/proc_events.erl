-module(proc_events).
-export([init/1]).

init(Mode) ->
    case Mode of
        ack ->
            ok=proc_lib:init_ack({accepted,self()}),
            wait();
        ack_parent ->
            ok=proc_lib:init_ack(proc_origin,{accepted,self()}),
            wait();
        reject -> proc_lib:init_fail({rejected,explicit},{exit,normal});
        reject_parent -> proc_lib:init_fail(proc_origin,{rejected,parent},{exit,{shutdown,not_started}});
        reject_error -> proc_lib:init_fail({rejected,error},{error,rejected});
        reject_throw -> proc_lib:init_fail({rejected,throw},{throw,rejected});
        reject_raise -> proc_lib:init_fail({rejected,raise},{error,rejected,[{given,location,0,[]}]});
        reject_invalid -> proc_lib:init_fail({rejected,invalid},{strange,bad,[]});
        reject_shape -> proc_lib:init_fail({rejected,shape},malformed);
        normal -> ok;
        exit_normal -> exit(normal);
        shutdown -> exit(shutdown);
        shutdown_term -> exit({shutdown,incomplete});
        timed -> wait();
        invalid ->
            proc_origin ! {waiting,self()},
            wait()
    end.

wait() ->
    receive release -> ok after 15000 -> exit(wait_timeout) end.
