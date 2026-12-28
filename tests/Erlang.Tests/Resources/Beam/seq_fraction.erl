%% Keep a nonzero remainder, distinct digit widths and both operand signs.
-module(seq_fraction).
-export([run/1,check/1,worker/4]).

run(Mode) -> rows(Mode,[0,1,2,3,4,5,6,7,8,16,32,38,39,40,41,42,43,44,45,46,47,48,64,96],[]).

args(aligned_zero,N) -> B=1 bsl 84, {0,(N-1)*B,B};
args(aligned_value,N) -> B=1 bsl 84, A=1 bsl 86, {A,A+(N-1)*B,B};
args(small_tail,N) -> B=1 bsl 84, {0,(N-1)*B+7,B};
args(big_tail,N) -> B=1 bsl 84, R=1 bsl 63, {0,(N-1)*B+R,B};
args(negative_tail,N) -> B=-(1 bsl 84), R=-(1 bsl 63), {0,(N-1)*B+R,B};
args(different_width,N) -> B=1 bsl 160, R=1 bsl 84, A=1 bsl 200, {A,A+(N-1)*B+R,B};
args(opposite_start,N) -> B=1 bsl 84, R=1 bsl 63, A=-(1 bsl 85), {A,A+(N-1)*B+R,B}.

rows(_,[],Acc) -> lists:reverse(Acc);
rows(Mode,[N|Rest],Acc) ->
    {A,B,S}=args(Mode,N),
    {P,M}=spawn_opt(?MODULE,worker,[self(),A,B,S],[monitor]),
    receive ready -> ok after 3000 -> error({ready,N}) end,
    Before = info(P,2000),
    P ! go,
    receive measured -> ok after 3000 -> error({measure,N}) end,
    After = info(P,2000),
    P ! finish,
    Answer = receive {answer,V} -> V after 3000 -> error({answer,N}) end,
    receive {'DOWN',M,process,P,normal} -> ok after 3000 -> error({exit,N}) end,
    rows(Mode,Rest,[{N,Before,After,Answer}|Acc]).

worker(P,A,B,S) ->
    P ! ready,
    receive go -> ok end,
    Values = case S of default -> lists:seq(A,B); _ -> lists:seq(A,B,S) end,
    P ! measured,
    receive finish -> ok end,
    P ! {answer,case Values of [] -> empty; [H|_] -> {length(Values),H,lists:last(Values)} end}.

info(_,0) -> error(unstable);
info(P,N) ->
    case process_info(P,[status,message_queue_len,stack_size,heap_size,total_heap_size,garbage_collection_info]) of
        [{status,waiting},{message_queue_len,0},{stack_size,S},{heap_size,H},{total_heap_size,T},
         {garbage_collection_info,[{old_heap_block_size,B},{heap_block_size,H},{mbuf_size,M},
                                  {recent_size,R},{stack_size,S},{old_heap_size,O},{heap_size,U}|_]}] ->
            {S,H,T,B,M,R,O,U};
        _ -> receive after 1 -> info(P,N-1) end
    end.

check([_|_]) -> ok.
