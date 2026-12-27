#!/usr/bin/env escript
-mode(compile).

main([Dir,Path]) ->
    {module,proc_budget}=code:load_abs(filename:join(Dir,"proc_budget")),
    Parent=self(),
    {P,M}=spawn_opt(fun() ->
        Limits=[0,233,234,239,240,245,246,250,251,252,253,254,257,258,300,450,465,466,467,512],
        Rows=[{{Mod,Limit},test(Mod,Limit)} || Mod<-[erlang,proc_lib],Limit<-Limits],
        Parent ! {done,Rows}
    end,[monitor,{min_heap_size,121536}]),
    receive
        {done,Data} ->
            ok=file:write_file(Path,term_to_binary(Data)),
            io:format("ok otp rows=~B~n",[length(Data)]);
        {'DOWN',M,process,P,R}->error(R)
    after 20000->error(timeout) end.

test(Mod,Limit) ->
    Opts=[monitor,{min_heap_size,233},{max_heap_size,#{size=>Limit,error_logger=>false,kill=>true}}],
    {P,M}=spawn_opt(proc_budget,enter,[self(),Mod],Opts),
    receive ready->ok; {'DOWN',M,process,P,R}->error({init,R}) after 5000->error(ready) end,
    Before=gc(),
    P ! go,
    case wait(P,4000) of
       undefined -> {stopped,down(P,M)};
       Snapshot ->
           During=gc(),
           P ! wake,
           receive
               awake ->
                   After=gc(),
                   P ! release,
                   {Snapshot,down(P,M),delta(During,Before),delta(After,During)};
               {'DOWN',M,process,P,Reason} -> {Snapshot,Reason,delta(During,Before),delta(gc(),During)}
           after 5000 -> error(no_wake)
           end
    end.
gc()->
    {C,W,0}=erlang:statistics(garbage_collection),
    {C,W}.
delta({N,X},{O,Y})->{N-O,X-Y}.
down(P,M)-> receive {'DOWN',M,process,P,R}->R after 5000->error(no_down) end.
wait(P,0)->error({waiting,process_info(P,status)});
wait(P,N)->
    case process_info(P,[status,current_function,heap_size,total_heap_size]) of
        [{status,waiting},{current_function,{erlang,hibernate,3}},{heap_size,H},{total_heap_size,T}]->{H,T};
        undefined->undefined;
        _->receive after 1->wait(P,N-1) end
    end.
