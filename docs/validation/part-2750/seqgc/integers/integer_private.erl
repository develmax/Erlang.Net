%% Exercise both instruction orders, repeated operands and separated calls.
-module(integer_private).
-export([run/1, worker/5, combine/4, check/1]).
-compile({no_inline,[separate/2,restore/1]}).

run(Mode) ->
    B = 1 bsl 84,
    C = 1 bsl 190,
    Max = (1 bsl 59) - 1,
    Min = -(1 bsl 59),
    Rows = [{0,B,B},{B,0,-B},{1,B,0},{B,1,0},{-1,B,0},{-B,-1,1},
            {0,-B,C},{-B,0,-C},{-1,-B,B},{B,-1,B},{B,1,-B},{B,-1,-B},
            {B,B,C},{B,-B,-C},{-B,-B,-C},{-B,B,C},
            {B,C,B},{C,B,-B},{-B,C,B},{-C,-B,-B},{C,C,C},{C,B+1,-C},{C+B,B+7,B+7},
            {Max,2,Min},{Min,-1,-1},{Min,Max,Max},{Max,-1,Max},{Min,1,-1},
            {Max,Max,C},{Max+1,1,-Max},{Min-1,-1,Min},{Min-1,1,1}],
    rows(Mode,Rows,0,[]).

combine(A,B,C,first) -> A * B + C;
combine(A,B,C,last) -> C + A * B;
combine(A,B,_,repeat) -> X = A * B, X + X;
combine(A,B,C,separate) -> separate(A * B,C).
separate(X,C) -> X + C.

rows(_,[],_,Acc) -> lists:reverse(Acc);
rows(Mode,[{A,B,C}|Xs],N,Acc) ->
    {P,M} = spawn_opt(?MODULE,worker,[self(),Mode,A,B,C],[monitor]),
    receive ready -> ok after 3000 -> error({ready,N}) end,
    Before = info(P,2000),
    P ! go,
    receive measured -> ok after 3000 -> error({measure,N}) end,
    During = info(P,2000),
    P ! collect,
    receive packed -> ok after 3000 -> error({collect,N}) end,
    After = info(P,2000),
    P ! finish,
    Value = receive {answer,R} -> R after 3000 -> error({answer,N}) end,
    receive {'DOWN',M,process,P,normal} -> ok after 3000 -> error({exit,N}) end,
    rows(Mode,Xs,N+1,[{N,Before,During,After,Value}|Acc]).

restore(N) -> N - 1.

worker(P,Mode,A0,B0,C0) ->
    A = restore(A0+1),
    B = restore(B0+1),
    C = restore(C0+1),
    true = garbage_collect(),
    P ! ready,
    receive go -> ok end,
    R = combine(A,B,C,Mode),
    P ! measured,
    receive collect -> ok end,
    true=garbage_collect(),
    P ! packed,
    receive finish -> ok end,
    P ! {answer,R}.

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

