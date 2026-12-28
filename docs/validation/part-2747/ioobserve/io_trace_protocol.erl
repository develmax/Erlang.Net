-module(io_trace_protocol).
-export([run/1]).

run(Observer) ->
    N=erlang:system_info(schedulers),
    erlang:process_flag(scheduler,1),
    First=erlang:system_info(scheduler_id),
    Initial=sample(Observer),
    Port=erlang:open_port({spawn,ram_file_drv},[binary]),
    Opened=command(Port,<<1,3:32,42,36,98>>),
    AfterOpen=sample(Observer),
    erlang:process_flag(scheduler,N),
    Last=erlang:system_info(scheduler_id),
    Data=command(Port,<<2,3:32>>),
    AfterRead=sample(Observer),
    true=erlang:port_close(Port),
    Closed=sample(Observer),
    Check=erlang:process_info(self(),[status,message_queue_len,messages]),
    {First,Last,Opened,Data,Initial,AfterOpen,AfterRead,Closed,Check}.

command(Port,Command) ->
    true=erlang:port_command(Port,Command),
    receive {Port,{data,Data}}->Data after 5000->error(port_timeout) end.

sample(Observer) ->
    1=erlang:trace(self(),true,['receive',{tracer,Observer}]),
    Value=erlang:statistics(io),
    1=erlang:trace(self(),false,['receive']),
    Value.
