#!/usr/bin/env escript
-mode(compile).

main([Dir,Path]) ->
    {module,proc_events}=code:load_abs(filename:join(Dir,"proc_events")),
    emergency=maps:get(level,logger:get_primary_config()),
    Rows=[{Case,run(Case)} || Case <- cases()],
    ok=file:write_file(Path,term_to_binary(Rows)),
    io:format("ok otp rows=~B success=~B stacks=~B~n",
              [length(Rows),length([ok||{_,R}<-Rows,element(1,R)=:=ready]),
               length([ok||{_,R}<-Rows,element(1,R)=:=exception])]).

cases() ->
    Starts=[{F,N,O} || F<-[start,start_link,start_monitor],N<-[3,4,5],
                        O<-case N of
                               5->[[],[link],[{priority,high},{message_queue_data,off_heap},{fullsweep_after,0}]];
                               _->[[]]
                           end],
    Common=[ack,ack_parent,reject,reject_parent,reject_error,reject_throw,reject_raise,
            reject_invalid,reject_shape,normal,exit_normal,shutdown,shutdown_term],
    [{F,N,Mode,infinity,O} || {F,N,O}<-Starts,Mode<-Common] ++
    [{F,N,timed,T,O} || {F,N,O}<-Starts,N>=4,T<-[0,15]] ++
    [{F,N,invalid,T,O} || {F,N,O}<-Starts,N>=4,T<-[invalid,-1,1.5,1 bsl 128,[0]]] ++
    [{init_p,3,guard,0,[parent,previous,invalid]},
     {init_p,5,guard,0,[parent,previous,1,f,[]]},
     {init_p,5,guard,0,[parent,previous,m,1,[]]},
     {init_p,5,guard,0,[parent,previous,m,f,1]}] ++
    [{F,3,guard,0,A} || F<-[wake_up,hibernate],A<-[[1,f,[]],[m,1,[]],[m,f,1]]] ++ direct_cases().

direct_cases() ->
    [{F,N,parent,Ancestors,A} ||
        {F,N,A}<-[{init_ack,1,[reply]},{init_fail,2,[reply,{exit,normal}]}],
        Ancestors<-[undefined,[],malformed,[missing_name],[42],[{bad}],[missing_name|tail]]] ++
    [{F,N,parent,undefined,[Dest|A]} ||
        {F,N,A}<-[{init_ack,2,[reply]},{init_fail,3,[reply,{exit,normal}]}],
        Dest<-[42,{bad},missing_name]] ++
    [{F,length(A)+length(Prefix),direct,[proc_origin|tail],Prefix++A} ||
        {F,A}<-[{init_ack,[reply]}|[{init_fail,[reply,E]} ||
                     E<-[{exit,shutdown},{error,denied},{throw,rejected},
                         {error,raised,[{given,location,0,[]}]},{strange,bad,[]},malformed]]],
        Prefix<-[[],[proc_origin]]].

shape({erlang,send,[Parent,{Tag,Pid,Value}],Location}) when Pid=:=self() ->
    {erlang,send,[Parent,{Tag,caller,Value}],Location};
shape(Frame) -> Frame.

run(Case) ->
    Parent=self(),
    {P,M}=spawn_monitor(fun() -> Parent ! {done,self(),run_one(Case)} end),
    receive
        {done,P,V} -> receive {'DOWN',M,process,P,normal} -> V after 5000 -> error(missing) end;
        {'DOWN',M,process,P,Reason} -> error({Case,Reason})
    after 12000 -> error({pending,Case})
    end.

run_one({F,_,Mode,Ancestors,A}) when Mode=:=parent;Mode=:=direct ->
    true=register(proc_origin,self()),
    put('$ancestors',Ancestors),
    Raw=call(F,A),
    case Mode of
        direct ->
            Tag=case F of init_ack->ack;init_fail->nack end,
            receive {Tag,Pid,reply} when Pid=:=self()->ok after 0 -> error(missing_delivery) end;
        parent -> ok
    end,
    receive Extra -> error({unexpected,Extra}) after 0 -> ok end,
    case Raw of
        {exception,C,R,S} -> {exception,C,R,[shape(Frame)||Frame<-S]};
        ok -> {ready,ok}
    end;
run_one({F,_,guard,_,Args}) ->
    {exception,error,function_clause,Stack}=call(F,Args),
    {exception,error,function_clause,Stack};
run_one({F,N,Mode,T,O}) ->
    process_flag(trap_exit,true),
    true=register(proc_origin,self()),
    Sentinels=[before_start,{ack,unrelated,other},{'DOWN',unrelated,process,wrong,normal}],
    [self() ! V || V<-Sentinels],
    Raw=call(F,lists:sublist([proc_events,init,[Mode],T,O],N)),
    [receive V -> ok after 0 -> error({missing,V}) end||V<-Sentinels],
    Linked=F=:=start_link orelse lists:member(link,O),
    case Mode of
        invalid ->
            {exception,error,timeout_value,Stack}=Raw,
            Pid=receive {waiting,Child}->Child after 3000 -> error(child) end,
            State=active(Pid,Linked,true),
            Pid ! release,
            {exception,error,timeout_value,Stack,State,collect(Pid,Linked,unknown)};
        _ ->
            {Result,Ref}=case F of
                             start_monitor -> {Ret,M}=Raw,true=is_reference(M),{Ret,M};
                             _ -> {Raw,none}
                         end,
            case Result of
                {accepted,Pid} ->
                    State=active(Pid,Linked,Ref=/=none),
                    Pid ! release,
                    {ready,accepted,State,collect(Pid,Linked,Ref)};
                _ ->
                    Closed=closed(),
                    {ready,Result,Closed,collect(undefined,false,Ref)}
            end
    end.

call(F,A) ->
    try erlang:apply(proc_lib,F,A)
    catch C:R:S ->
        {exception,C,R,lists:takewhile(fun({M,_,_,_})->M=/=?MODULE end,S)}
    end.

active(Pid,Linked,Monitored) ->
    {links,Links}=process_info(self(),links),
    {monitors,Monitors}=process_info(self(),monitors),
    {links,Inbound}=process_info(Pid,links),
    {monitored_by,Observers}=process_info(Pid,monitored_by),
    Self=self(),
    Links=case Linked of true->[Pid]; false->[] end,
    Inbound=case Linked of true->[Self]; false->[] end,
    Monitors=case Monitored of true->[{process,Pid}]; false->[] end,
    Observers=case Monitored of true->[Self]; false->[] end,
    {active,Linked,Monitored}.

closed() ->
    {links,[]}=process_info(self(),links),
    {monitors,[]}=process_info(self(),monitors),
    closed.

collect(Pid,Linked,Ref) ->
    Exit=case Linked of
             true -> receive {'EXIT',Pid,Reason}->Reason after 4000 -> error(no_exit) end;
             false -> none
         end,
    Down=case Ref of
             none -> none;
             _ -> receive {'DOWN',M,process,Child,Why}
                        when (Ref=:=unknown orelse M=:=Ref), (Pid=:=undefined orelse Child=:=Pid),
                             is_reference(M), is_pid(Child) -> Why
                  after 4000 -> error(no_down) end
         end,
    closed=closed(),
    receive Unexpected -> error({unexpected,Unexpected}) after 0 -> ok end,
    {Exit,Down}.
