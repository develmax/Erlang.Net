-module(heap_resource).
-export([run/0, make/2]).
make(_,_) -> erlang:nif_error(not_loaded).

run() ->
    ok = erlang:load_nif("./heap_resource",0),
    [probe(Type, Shared, Limit) || Type <- [reference, binary, writable],
        {Shared,Limit} <- [{false,10000},{true,10000},{true,200000}]],
    ok.

probe(Type,Shared,Limit) ->
    {Pid,Ref} = spawn_opt(fun() ->
        Before = usage(),
        X = case Type of
            reference -> make(1048576,0);
            binary -> make(1048576,1);
            writable -> grow(append(<<>>,7))
        end,
        After = usage(),
        put(hold,X),
        garbage_collect(),
        Collected = usage(),
        {binary,Rows} = process_info(self(),binary),
        exit({alive,Before,After,Collected,[Size || {_,Size,_} <- Rows]})
    end,[monitor,{min_heap_size,4096},{max_heap_size,#{size=>Limit,
        include_shared_binaries=>Shared,error_logger=>false}}]),
    receive
        {'DOWN',Ref,process,Pid,Reason} ->
            io:format("~p ~p ~p ~p~n",[Type,Shared,Limit,Reason])
    after 5000 -> error(timeout)
    end.

usage() ->
    {garbage_collection_info,Info} = process_info(self(),garbage_collection_info),
    proplists:get_value(bin_vheap_size,Info) + proplists:get_value(bin_old_vheap_size,Info).

append(B,N) -> <<B/binary,N>>.
grow(B) -> <<B/binary,8,0:2048>>.
