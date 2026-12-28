%% Compare fresh arithmetic results, input aliases and stable post-GC ownership.
-module(integer_arithmetic).
-export([run/1, worker/4, check/1]).

run(Mode) ->
    B = 1 bsl 84,
    C = 1 bsl 190,
    Small = (1 bsl 59) - 1,
    Min = -(1 bsl 59),
    Input = [{0,B},{B,0},{1,B},{B,1},{-1,B},{B,-1},
             {0,-B},{-B,0},{1,-B},{-B,1},{-1,-B},{-B,-1},
             {B,B},{B,-B},{-B,-B},{-B,B},
             {B,C},{C,B},{-B,C},{-C,-B},{C,C},{C,B+1},{C+B,B+7},
             {Small,1},{Min,-1},{Min,Small},{Small,-1},{Min,1},
             {Small,Small},{Small+1,1},{Min-1,-1},{Min-1,1}],
    Pairs = case Mode of
        quotient -> [Pair || {_,D}=Pair <- Input, D=/=0];
        remainder -> [Pair || {_,D}=Pair <- Input, D=/=0];
        _ -> Input
    end,
    rows(Mode,Pairs,0,[]).

rows(_,[],_,Acc) -> lists:reverse(Acc);
rows(Mode,[{A,B}|Xs],N,Acc) ->
    {P,M} = spawn_opt(?MODULE,worker,[self(),Mode,A,B],[monitor]),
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

worker(P,Mode,A,B) ->
    P ! ready,
    receive go -> ok end,
    R = case Mode of
       add -> A+B;
       subtract -> A-B;
       multiply -> A*B;
       quotient -> A div B;
       remainder -> A rem B;
       bit_and -> A band B;
       bit_or -> A bor B;
       bit_xor -> A bxor B
    end,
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
