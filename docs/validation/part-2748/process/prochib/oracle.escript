#!/usr/bin/env escript
-mode(compile).

main([Dir,Path]) ->
    {module,proc_pause}=code:load_abs(filename:join(Dir,"proc_pause")),
    Rows=[{Case,run(Case)}||Case<-cases()],
    ok=file:write_file(Path,term_to_binary(Rows)),
    io:format("ok otp rows=~B~n",[length(Rows)]).

cases() ->
    [{F,V} || F<-[hibernate,wake_up,init_fun,init_mfa,spawn_fun,spawn_mfa,metadata],
              V<-[empty,atom,negative,small,large,huge,real,pid,reference,external,
                  list,improper,long_list,tuple,nested,repeated,map,bytes,small_binary,
                  large_binary,sub_binary,partial,empty_tuple]].

payload(empty) -> [];
payload(atom) -> even;
payload(negative) -> -39;
payload(small) -> 1 bsl 58;
payload(large) -> 1 bsl 59;
payload(huge) -> -(1 bsl 130);
payload(real) -> 3.25;
payload(pid) -> self();
payload(reference) -> make_ref();
payload(external) -> fun proc_pause:sleep/0;
payload(list) -> lists:seq(1,8);
payload(improper) -> [head|tail];
payload(long_list) -> lists:seq(1,160);
payload(tuple) -> list_to_tuple(lists:seq(1,16));
payload(nested) -> {nested,lists:seq(1,4)};
payload(repeated) -> L=lists:seq(1,4),{L,L};
payload(map) -> maps:from_list([{N,{field,N}} || N<-lists:seq(1,5)]);
payload(bytes) -> binary:copy(<<73>>,3);
payload(small_binary) -> binary:copy(<<73>>,64);
payload(large_binary) -> binary:copy(<<73>>,512);
payload(sub_binary) -> binary:part(binary:copy(<<73>>,512),8,127);
payload(partial) -> <<7:4>>;
payload(empty_tuple) -> {}.

run(Case) ->
    Parent=self(),
    {P,M}=spawn_monitor(fun() -> Parent ! {done,self(),run_one(Case)} end),
    receive
        {done,P,V} -> receive {'DOWN',M,process,P,normal} -> V after 5000 -> error(missing) end;
        {'DOWN',M,process,P,Reason} -> error({Case,Reason})
    after 12000 -> error({pending,Case})
    end.

make_payload(K) when K=:=large;K=:=huge;K=:=real;K=:=improper;K=:=partial ->
    binary_to_term(term_to_binary(payload(K)));
make_payload(K) -> payload(K).

ancestors() -> binary_to_term(term_to_binary([prior])).

run_one({F,K}) ->
    true=register(proc_origin,self()),
    V=make_payload(K),
    {Pid,Ref}=launch(F,V),
    Sleep=case F of
              wake_up -> direct;
              _ ->
                  wait(Pid,3000),
                  First=info(Pid),
                  [ok=gc(Pid,Type,First) || Type<-[major,minor]],
                  Pid ! again,
                  receive {cycle,Pid}->ok after 5000->error(no_cycle) end,
                  wait(Pid,3000),
                  {First,info(Pid)}
          end,
    Pid ! wake,
    Pid ! sentinel,
    Reply=receive
              {resumed,Pid,V,A,I,Kept,Label,Initial}->{A,I,Kept,Label,Initial};
              {'DOWN',Ref,process,Pid,Why}->error({failed,F,K,Why});
              Bad->error({bad,F,K,Bad})
          after 5000->error({no_reply,F,K}) end,
    Pid ! release,
    receive {'DOWN',Ref,process,Pid,normal}->ok after 5000 -> error(not_down) end,
    {resumed,Sleep,Reply}.

gc(Pid,Type,First) ->
    true=erlang:garbage_collect(Pid,[{type,Type}]),
    First=info(Pid),
    Id=make_ref(),
    async=erlang:garbage_collect(Pid,[{async,Id},{type,Type}]),
    receive {garbage_collect,Id,true}->ok after 5000->error({gc_reply,Type}) end,
    First=info(Pid),
    ok.

launch(hibernate,V) -> spawn_monitor(proc_lib,hibernate,[proc_pause,wake,[V]]);
launch(metadata,V) -> spawn_monitor(proc_pause,metadata,[V]);
launch(wake_up,V) -> spawn_monitor(proc_lib,wake_up,[proc_pause,wake,[V]]);
launch(init_fun,V) ->
    {P,M}=spawn_monitor(proc_lib,init_p,[proc_origin,ancestors(),fun proc_pause:sleep/0]),
    P ! {sleep,V},
    {P,M};
launch(init_mfa,V) -> spawn_monitor(proc_lib,init_p,[proc_origin,ancestors(),proc_pause,enter,[V]]);
launch(spawn_fun,V) ->
    {P,M}=proc_lib:spawn_opt(fun proc_pause:sleep/0,[monitor]),
    P ! {sleep,V},
    {P,M};
launch(spawn_mfa,V) -> proc_lib:spawn_opt(proc_pause,enter,[V],[monitor]).

wait(Pid,0) -> error({never_waited,process_info(Pid,status)});
wait(Pid,N) ->
    case process_info(Pid,[status,current_function]) of
        [{status,waiting},{current_function,{erlang,hibernate,3}}] -> ok;
        undefined -> error(early_exit);
        _ -> receive after 1 -> wait(Pid,N-1) end
    end.

info(Pid) ->
    Self=self(),
    {monitored_by,[Self]}=process_info(Pid,monitored_by),
    {links,[]}=process_info(Pid,links),
    process_info(Pid,[initial_call,status,current_function,current_location,current_stacktrace,
                      stack_size,heap_size,total_heap_size,garbage_collection_info]).
