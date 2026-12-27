#!/usr/bin/env escript
-mode(compile).

main([Expected,Actual,Label]) ->
    {ok,Oracle}=file:read_file(Expected),
    {ok,Observed}=file:read_file(Actual),
    Rows=binary_to_term(Oracle),
    Rows=binary_to_term(Observed),
    1040=length(Rows),
    1040=length(lists:usort([Key || {Key,_} <- Rows])),
    668=length([ok || {_,{ready,_,_,_,_,_,_,_,_,false}} <- Rows]),
    214=length([ok || {_,{exception,error,badarg,[{erlang,_,_,_}|_]}} <- Rows]),
    152=length([ok || {_,{reply,_,error,badopt}} <- Rows]),
    4=length([ok || {{'shape.arguments-atom',spawn_request,_,_},{reply,_,error,noconnection}} <- Rows]),
    2=length([ok || {_,{child_exit,{{badfun,{launch_policy,worker}},_}}} <- Rows]),
    lists:foreach(fun({Id,Limit}) ->
        Samples=[{F,N} || {{Case,F,N,_},{ready,_,_,_,_,Flags,{_,Young,Old},_,_,_}} <- Rows,
                   Case =:= Id, Young =:= Limit, Old =:= Limit,
                   proplists:get_value(min_bin_vheap_size,Flags) =:= Limit],
        Required=[{F,N} || F <- [spawn_opt,spawn_request], N <- [2,3,4,5]],
        Required=Samples
    end, [{'resource-policy.bin-between-classes',46422},
          {'vheap.priority-normal',75113},{'vheap.scheduler-default',75113},
          {'vheap.sweep-zero',75113},{'vheap.vm-min',75113},{'vheap.max-zero',75113},
          {'vheap.monitor',46422},{'vheap.link',46422},{'vheap.queue-off',46422},
          {'vheap.async',46422},{'vheap.second-bin',46422}]),
    io:format("ok ~s exact=~B~n",[Label,length(Rows)]).
