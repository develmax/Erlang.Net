#!/usr/bin/env escript
-mode(compile).

main([Expected,Actual,Label,Profile]) ->
    {ok,Oracle}=file:read_file(Expected),
    {ok,Observed}=file:read_file(Actual),
    Rows=binary_to_term(Oracle),
    Rows=binary_to_term(Observed),
    Size=case Profile of "controlled" -> 161; "source" -> 138; "metadata" -> 138; "dynamic" -> 138 end,
    Size=length(Rows),
    Size=length(lists:usort([Case||{Case,_}<-Rows])),
    23=length([ok || {{wake_up,_},{resumed,direct,_}} <- Rows]),
    case Profile of
        "controlled" ->
            138=length([ok || {_,{resumed,{Snapshot,Snapshot},_}} <- Rows]),
            23=length([ok || {{metadata,_},{resumed,_,{undefined,undefined,
                    {{present,43},{present,44}},{sleep,18},{initial_call,{proc_pause,metadata,1}}}}} <- Rows]),
            [ok=check_snapshot(A) || {_,{resumed,{A,A},_}}<-Rows],
            13=block(hibernate,empty,Rows),
            21=block(hibernate,large_binary,Rows),
            333=block(hibernate,long_list,Rows),
            37=block(metadata,empty,Rows);
        _ ->
            115=length([ok || {_,{resumed,Snapshot,_}} <- Rows,is_list(Snapshot)])
    end,
    io:format("ok ~s exact=~B~n",[Label,Size]).

block(F,K,Rows) ->
    {_,{resumed,{A,A},_}}=lists:keyfind({F,K},1,Rows),
    proplists:get_value(heap_size,A).

check_snapshot(A) ->
    {erlang,hibernate,3}=proplists:get_value(current_function,A),
    waiting=proplists:get_value(status,A),
    1=proplists:get_value(stack_size,A),
    G=proplists:get_value(garbage_collection_info,A),
    1=proplists:get_value(stack_size,G),
    Live=proplists:get_value(heap_size,G),
    Live=proplists:get_value(recent_size,G),
    Capacity=Live+5,
    Capacity=proplists:get_value(heap_block_size,G),
    Capacity=proplists:get_value(heap_size,A),
    Capacity=proplists:get_value(total_heap_size,A),
    ok.
