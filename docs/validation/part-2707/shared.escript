#!/usr/bin/env escript
-mode(compile).

main(_) ->
    B = binary:copy(<<42>>,1048576),
    [run(Mode,T,V,S,N) || Mode <- [hold,on_heap,off_heap],
        {T,V} <- [{whole,B},{slice,binary:part(B,1,100)},
                  {twice,{B,B}},{tiny,binary:part(B,1,32)}],
        {S,N} <- [{false,10000},{true,10000},{true,200000}]].

run(Mode,T,V,S,N) ->
    Queue = case Mode of hold -> []; _ -> [{message_queue_data,Mode}] end,
    {P,R} = spawn_opt(fun() ->
        case Mode of
            hold -> receive X -> put(hold,X) end;
            _ -> receive ready -> ok end
        end,
        garbage_collect(),
        {binary,Rows} = process_info(self(),binary),
        {heap_size,H} = process_info(self(),heap_size),
        {total_heap_size,Total} = process_info(self(),total_heap_size),
        exit({alive,[Size || {_,Size,_} <- Rows],H =:= Total})
    end,[monitor,{max_heap_size,#{size=>N,include_shared_binaries=>S,error_logger=>false}}|Queue]),
    P ! {setup,V},
    case Mode of hold -> ok; _ -> P ! ready end,
    receive
        {'DOWN',R,process,P,Reason} ->
            io:format("~p ~p ~p ~p ~p~n",[Mode,T,S,N,Reason])
    after 5000 -> error(timeout)
    end.
