%% Measure the same immutable probe inside a fresh MFA worker on each VM.
-module(seq_driver).
-export([run/1,worker/2,check/1]).

run(Profile) ->
    Extra = case Profile of
                fresh -> [];
                reserved -> [{min_heap_size,17731}];
                medium -> [{min_heap_size,610}]
            end,
    {P,M} = spawn_opt(?MODULE,worker,[self(),calls],[monitor|Extra]),
    receive ready -> ok after 3000 -> error(start) end,
    Before = info(P,2000),
    P ! go,
    receive measured -> ok after 3000 -> error(measure) end,
    After = info(P,2000),
    P ! finish,
    Answer = receive {answer,V} -> V after 3000 -> error(answer) end,
    receive {'DOWN',M,process,P,normal} -> ok after 3000 -> error(exit) end,
    {Before,Answer,After}.

worker(P,Case) ->
    P ! ready,
    receive go -> ok end,
    Values = seq_sites:run(Case),
    P ! measured,
    receive finish -> ok end,
    P ! {answer,Values}.

info(_,0) -> error(unstable);
info(P,N) ->
    case process_info(P,[status,message_queue_len,stack_size,heap_size,total_heap_size,garbage_collection_info]) of
        [{status,waiting},{message_queue_len,0},{stack_size,S},{heap_size,H},{total_heap_size,T},
         {garbage_collection_info,[{old_heap_block_size,B},{heap_block_size,H},{mbuf_size,M},
                                  {recent_size,R},{stack_size,S},{old_heap_size,O},{heap_size,U}|_]}] ->
            {S,H,T,B,M,R,O,U};
        _ -> receive after 1 -> info(P,N-1) end
    end.

check({_,[_|_],_}) -> ok.
