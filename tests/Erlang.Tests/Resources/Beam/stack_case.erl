-module(stack_case).
-export([run/1, child/2, launch/2, sample/1, self_report/2, contract/1]).

run(Name) ->
    try outer(Name) of
        V -> {ok,V}
    catch Class:Reason -> {Class, Reason}
    end.

outer(Mode) -> {Mode,read(Mode)}.
read(dump) -> process_info(self(),backtrace);
read({nest,D}) when D>0 -> {D,read({nest,D-1})};
read({nest,0}) -> process_info(self(),backtrace);
read(sensitive) ->
    put(key, value), self() ! message, put('$process_label', observer),
    Old = process_flag(sensitive,true),
    On = process_flag(sensitive,true),
    I1 = fields(), I2 = process_info(self(),message_queue_len),
    I3 = process_info(self(),[message_queue_len,messages,message_queue_len]),
    WasOn = process_flag(sensitive,false),
    I4 = fields(),
    {Old,On,I1,I2,I3,WasOn,I4};
read(invalid) -> process_flag(sensitive,mistake);
read(Flag) when is_boolean(Flag) -> process_flag(sensitive,Flag).

fields() -> process_info(self(),[messages,message_queue_len,dictionary,{dictionary,key},label,backtrace,trace]).

launch(P, Flag) -> spawn(?MODULE,child,[P,Flag]).
child(P, Flag) ->
    put(key,value), self() ! message, put('$process_label', observer),
    case Flag of untouched -> ok; _ -> process_flag(sensitive,Flag) end,
    try {Flag,wait(P,{stack,123})}
    catch _:_ -> failed end.

wait(P,Data) ->
    P ! ready,
    wait_more(P,Data).

wait_more(P,Data) ->
    receive
        {inspect,Pid} -> Pid ! fields(), wait_more(P,Data);
        {switch,Mode} -> process_flag(sensitive,Mode), P ! switched, wait_more(P,Data);
        Mark when Mark =:= visible; Mark =:= concealed -> P ! observed, wait_more(P,Data);
        stop -> Data
    end.

self_report(Parent, Kind) -> Parent ! {self(),run(Kind)}.

sample({remote,Flag}) ->
    P=launch(self(),Flag),
    receive ready -> ok after 10000 -> exit(ready_failed) end,
    try
        {backtrace,Trace} = process_info(P,backtrace),
        Snapshot = process_info(P,[backtrace,dictionary,messages,message_queue_len,
                                   {dictionary,key},label,trace,backtrace]),
        Info = process_info(P),
        All = process_info(P,selectors()),
        P ! {inspect,self()},
        Fields = receive V -> V after 10000 -> exit(request_failed) end,
        {Trace, Snapshot, Info, All, Fields}
    after P ! stop end;
sample({trace, Mode}) ->
    P = launch(self(), untouched),
    receive ready -> ok after 10000 -> exit(ready_failed) end,
    try
        1 = erlang:trace(P,true,[send,'receive',{tracer,self()}]),
        P ! {switch,Mode},
        receive switched -> ok after 10000 -> exit(switch_failed) end,
        During = process_info(P,trace),
        P ! concealed,
        receive observed -> ok after 10000 -> exit(observed_failed) end,
        P ! {switch,false},
        receive switched -> ok after 10000 -> exit(switch_failed) end,
        After = process_info(P,trace),
        P ! visible,
        receive observed -> ok after 10000 -> exit(observed_failed) end,
        {During,After,events(P,[])}
    after P ! stop end;
sample(Kind) ->
    {P,M}=spawn_monitor(?MODULE,self_report,[self(),Kind]),
    receive
        {P,V} -> receive {'DOWN',M,process,P,normal} -> V after 10000 -> exit(down_failed) end;
        {'DOWN',M,process,P,E} -> {died,E}
    after 10000 -> exit(spawn_failed) end.

events(P,Acc) ->
    receive
        {trace,P,send,observed,_} -> events(P,[sent|Acc]);
        {trace,P,'receive',M} when M =:= concealed; M =:= visible -> events(P,[M|Acc]);
        {trace,P,'receive',_} -> events(P,Acc);
        {trace,P,send,_,_} -> events(P,Acc)
    after 0 -> Acc
    end.

selectors() ->
    [registered_name,current_function,initial_call,status,messages,message_queue_len,
     links,monitors,monitored_by,dictionary,trap_exit,error_handler,heap_size,
     stack_size,memory,garbage_collection,group_leader,reductions,priority,trace,
     binary,sequential_trace_token,catchlevel,backtrace,last_calls,total_heap_size,
     suspending,min_heap_size,min_bin_vheap_size,max_heap_size,current_location,
     current_stacktrace,message_queue_data,garbage_collection_info,magic_ref,
     fullsweep_after,parent,async_dist,{dictionary,key},label,priority_messages].

%% Fixed catalog checks complement the full pointer-aware stack comparison.
contract(dump) ->
    {ok,{dump,{backtrace,<<"Program counter: ",Rest/binary>>}}}=sample(dump),
    {byte_size(Rest)>0};
contract(sensitive) ->
    {ok,{sensitive,{Off,On,Hidden,N,Repeated,Previous,Visible}}}=sample(sensitive),
    [{messages,L},{message_queue_len,Count},{dictionary,D},{{dictionary,key},Value},
     {label,Label},{backtrace,<<"Program counter: ",_/binary>>},{trace,T}]=Visible,
    {Off,On,Hidden,N,Repeated,Previous,L,Count,length(D),Value,Label,T};
contract(K) -> sample(K).
