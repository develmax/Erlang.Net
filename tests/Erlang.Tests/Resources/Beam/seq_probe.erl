%% Standalone controls for lists:seq/2,3 and live generation sizes.
-module(seq_probe).
-export([run/1,check/1,work/3,bounded/2]).

run(Shape) when Shape =:= up; Shape =:= down; Shape =:= step ->
    rows(Shape,[0,1,2,3,4,5,6,7,8,100,108,109,110,111,112,113,114,115,116,117,
                200,300,304,305,306,350,500,700,960,1000,1023,1024,1025,1600,2048],[]);
run(errors) ->
    [attempt(Args) || Args <- [[bad,1],[1,bad],[1,0],[2,0],[bad,1,2],[1,bad,2],
                             [3,4,bad],[1,2,0],[1,-1,1],[1,3,-1],[1,-2,2],[0,3,-2]]];
run(boundaries) ->
    Big = 1 bsl 84,
    [attempt(Args) || Args <- [[3,3],[2,1],[1,4],[3,3,0],[-3,-3,0],[2,1,1],[0,1,-1],
                             [8,-8,-3],[-10,20,7],[10,-10,-7],[Big,Big+3],[-Big,-Big+3],
                             [-Big,Big,Big],[Big,-Big,-Big],[0,Big,Big+1],[0,-Big,-Big-1],
                             [Big,Big,0],[3,4,Big],[4,3,-Big],[0,-1,Big],[0,1,-Big]]];
run(limit) -> bound(limit,8192,[{max_heap_size,#{size=>610,kill=>true,error_logger=>false}}]);
run(cancel) -> bound(cancel,65536,[]).

attempt(Args) ->
    try apply(lists,seq,Args) of V -> {ok,V} catch Class:Reason -> {Class,Reason} end.

bound(Key, Size, Extra) ->
    {Pid,M} = spawn_opt(?MODULE,bounded,[self(),Size],[monitor|Extra]),
    receive begun -> ok after 3000 -> error(start) end,
    case Key of cancel -> exit(Pid,kill); limit -> ok end,
    receive {'DOWN',M,process,Pid,Reason} -> {Key,Reason} after 6000 -> error(live) end.

bounded(P,Size) ->
    P ! begun,
    Values = lists:seq(1,Size),
    P ! {length(Values),hd(Values),lists:last(Values)}.

rows(_,[],Acc) -> lists:reverse(Acc);
rows(Shape,[N|Rest],Acc) ->
    {Pid,M} = spawn_opt(?MODULE,work,[self(),Shape,N],[monitor]),
    receive ready -> ok after 3000 -> error({ready,N}) end,
    Info = inspect(Pid,2000),
    Pid ! continue,
    Answer = receive {answer,Value} -> Value after 3000 -> error({answer,N}) end,
    receive {'DOWN',M,process,Pid,normal} -> ok after 3000 -> error({down,N}) end,
    rows(Shape,Rest,[{N,Info,Answer}|Acc]).

work(P,Shape,N) ->
    Live = case Shape of
        up -> lists:seq(1,N);
        down -> lists:seq(N,1,-1);
        step -> lists:seq(0,N*7-1,7)
    end,
    P ! ready,
    receive continue -> ok end,
    P ! {answer,case Live of [] -> empty; [Head|_] -> {length(Live),Head,lists:last(Live)} end}.

inspect(_,0) -> error(wait);
inspect(P,N) ->
    case process_info(P,[status,message_queue_len,stack_size,heap_size,total_heap_size,garbage_collection_info]) of
        [{status,waiting},{message_queue_len,0},{stack_size,S},{heap_size,H},{total_heap_size,T},
         {garbage_collection_info,[{old_heap_block_size,B},{heap_block_size,H},{mbuf_size,M},
                                  {recent_size,R},{stack_size,S},{old_heap_size,O},{heap_size,U}|_]}] ->
            {S,H,T,B,M,R,O,U};
        _ -> receive after 1 -> inspect(P,N-1) end
    end.

check({Kind,killed}) when Kind =:= cancel; Kind =:= limit -> ok;
check([_|_]) -> ok.
