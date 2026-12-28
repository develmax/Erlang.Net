%% Observe identity-preserving operations via literal placement across spawn and GC.
-module(integer_identity).
-export([run/1,check/1,worker/2,identity/1]).

run(Mode) ->
    B=1 bsl 84, Z=?MODULE:identity(0), I=?MODULE:identity(1),
    {Base,Inputs} = case Mode of
        literal -> {B,[B,B+Z,Z+B,B-Z,B*I,I*B,B+(I-Z),B-I,B*Z,Z*B]};
        negative -> {-B,[-B,-B+Z,Z+(-B),-B-Z,(-B)*I,I*(-B),-B+(I-Z),-B-I,(-B)*Z,Z*(-B)]};
        private -> A=B+I, {A,[A,A+Z,Z+A,A-Z,A*I,I*A,A+(I-Z),A-I,A*Z,Z*A]};
        dynamic -> X=?MODULE:identity(B), {X,[X,X+Z,Z+X,X-Z,X*I,I*X,X+(I-Z),X-I,X*Z,Z*X]}
    end,
    rows(Base,Inputs,0,[]).

identity(Input) -> Input.

rows(_,[],_,Acc) -> lists:reverse(Acc);
rows(B,[X|Xs],N,Acc) ->
    {P,M}=spawn_opt(?MODULE,worker,[self(),X],[monitor]),
    receive ready -> ok after 3000 -> error({ready,N}) end,
    Before = info(P,2000),
    P ! go,
    receive measured -> ok after 3000 -> error({measure,N}) end,
    After = info(P,2000),
    P ! finish,
    receive {answer,X} -> ok after 3000 -> error({answer,N}) end,
    receive {'DOWN',M,process,P,normal} -> ok after 3000 -> error({exit,N}) end,
    rows(B,Xs,N+1,[{N,Before,After,{X-B}}|Acc]).

worker(P,X) ->
    P ! ready,
    receive go -> ok end,
    true=garbage_collect(),
    P ! measured,
    receive finish -> ok end,
    P ! {answer,X}.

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
