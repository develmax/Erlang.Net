#!/usr/bin/env escript
-mode(compile).

main([Dir,Path]) ->
    {module,proc_budget}=code:load_abs(filename:join(Dir,"proc_budget")),
    receive after 1500 -> ok end,
    Parent=self(),
    {P,M}=spawn_opt(fun() ->
        Plain=[{Mod,H,H+N,F,K,S,0}
               || Mod<-[erlang,proc_lib], H<-[233,376], F<-[0,24],
                  K<-[true,false], S<-[true,false], N<-[0,12,13,19,20,25]],
        WithBin=[{Mod,233,233+N,24,K,S,512}
                 || Mod<-[erlang,proc_lib], K<-[true,false], S<-[true,false],
                    N<-[0,19,20,40,47,48,64,84,96,110,130,170]],
        Parent ! {done,[{Req,test(Req)} || Req<-Plain++WithBin]}
    end,[monitor,{min_heap_size,514838}]),
    receive
        {done,Rows} ->
            ok=file:write_file(Path,term_to_binary(Rows)),
            io:format("ok otp rows=~B~n",[length(Rows)]);
        {'DOWN',M,process,P,R}->error(R)
    after 90000 -> error(timeout) end.

test({Mod,H,Limit,F,K,S,B}) ->
    Max=#{size=>Limit,error_logger=>false,kill=>K,include_shared_binaries=>S},
    Opts=[monitor,{min_heap_size,H},{fullsweep_after,F},{max_heap_size,Max}],
    Payload=case B of 0->none; _->binary:copy(<<73>>,B) end,
    {P,M}=spawn_opt(proc_budget,enter,[self(),Mod,Payload],Opts),
    receive
        ready ->
            Before=gc(),
            P ! go,
            case wait(P,true,4000) of
                undefined -> {stopped,down(P,M),delta(gc(),Before)};
                Sleep ->
                    During=gc(),
                    P ! wake,
                    receive
                        awake ->
                            Active=wait(P,false,4000),
                            After=gc(),
                            P ! release,
                            {Sleep,Active,down(P,M),delta(During,Before),delta(After,During)};
                        {'DOWN',M,process,P,R} ->
                            {Sleep,R,delta(During,Before),delta(gc(),During)}
                    after 5000 -> error(no_wake) end
            end;
        {'DOWN',M,process,P,Reason} -> {init,Reason}
    after 5000 -> error(no_ready) end.

gc()->
    {C,W,0}=erlang:statistics(garbage_collection),
    {C,W}.
delta({N,X},{O,Y})->{N-O,X-Y}.
down(P,M)->receive {'DOWN',M,process,P,R}->R after 5000->error(no_down) end.

wait(P,_,0)->error({waiting,process_info(P,status)});
wait(P,Sleep,N)->
    case process_info(P,[status,current_function,heap_size,total_heap_size,garbage_collection]) of
        [{status,waiting},{current_function,MFA},{heap_size,H},{total_heap_size,T},{garbage_collection,G}]
          when not Sleep; MFA=:={erlang,hibernate,3} -> {H,T,G};
        undefined->undefined;
        _->receive after 1->wait(P,Sleep,N-1) end
    end.
