-module(proc_policy).
-export([worker/0,init/0]).

init() ->
    ok=proc_lib:init_ack({ok,self()}),
    worker().

worker() ->
    ok=proc_lib:set_label({worker,17}),
    {parent,Owner}=process_info(self(),parent),
    Binding=process_flag(scheduler,0),
    Async=process_flag(async_dist,false),
    Owner ! {ready,self(),Binding,Async,get('$ancestors'),get('$initial_call')},
    receive stop -> ok end.
