#!/usr/bin/env escript
-mode(compile).

%% Report differences after the independent full comparison. This diagnostic
%% does not replace verify.escript or alter the failing result of the probe.
main([Expected,Actual]) ->
    {ok,Reference}=file:read_file(Expected),
    {ok,Observed}=file:read_file(Actual),
    Rows=binary_to_term(Reference),
    Values=binary_to_term(Observed),
    138=length(Rows),
    138=length(Values),
    Counts=lists:foldl(
        fun({{{F,K},X},{{F,K},Y}},Acc) ->
            Key={F,category(X,Y)},
            maps:update_with(Key,fun(N)->N+1 end,1,Acc)
        end,#{},lists:zip(Rows,Values)),
    io:format("~w~n",[lists:sort(maps:to_list(Counts))]).

category(X,X) -> exact;
category({resumed,A,Metadata},{resumed,B,Metadata}) when is_list(A),is_list(B) ->
    try
        {H,All,Live,Block,Recent,Other,GC}=split(A),
        {H2,All2,Live2,Block2,Recent2,Other,GC}=split(B),
        Delta=H2-H,
        Delta=All2-All,
        Delta=Live2-Live,
        Delta=Block2-Block,
        Delta=Recent2-Recent,
        {heap_words,Delta}
    catch _:_ -> other end;
category(_,_) -> other.

split(A) ->
    [Initial,Status,Current,Location,Stack,StackSize,
     {heap_size,H},{total_heap_size,All},{garbage_collection_info,GC}]=A,
    [OldBlock,{heap_block_size,Block},Mbuf,{recent_size,Recent},GCStack,Old,
     {heap_size,Live}|Rest]=GC,
    {H,All,Live,Block,Recent,[Initial,Status,Current,Location,Stack,StackSize],
     [OldBlock,Mbuf,GCStack,Old|Rest]}.
