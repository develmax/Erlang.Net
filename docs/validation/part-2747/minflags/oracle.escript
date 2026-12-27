#!/usr/bin/env escript
-mode(compile).

main([Dir, Path]) ->
    {module,dynamic_minimum}=code:load_abs(filename:join(Dir,"dynamic_minimum")),
    [{min_heap_size,233},{min_bin_vheap_size,46422}] = [erlang:system_info(K) || K <- keys()],
    Rows=worker([], commands()),
    Raised=worker([{min_heap_size,2000},{min_bin_vheap_size,200000}],
                  [major, {change,min_heap_size,0},{change,min_bin_vheap_size,0},
                   major, retain_local, major, minor, inspect, release, major, major]),
    Defaults=worker([], [{default,min_heap_size,2000}, {default,min_bin_vheap_size,200000},
                         {change,min_heap_size,10},{change,min_bin_vheap_size,100},
                         {default,min_heap_size,233},{default,min_bin_vheap_size,46422},
                         {change,min_heap_size,0},{change,min_bin_vheap_size,0}]),
    [{min_heap_size,233},{min_bin_vheap_size,46422}] = [erlang:system_info(K) || K <- keys()],
    Errors=[{K,V,outcome(K,V)} || K<-keys(),V<-invalid()],
    Peaks=[{Max,peak(Max)} || Max <- [3000,8000]],
    ok=file:write_file(Path,term_to_binary({Rows,Raised,Defaults,Errors,Peaks})),
    io:format("ok otp steps=~B errors=~B peaks=~w~n",
               [length(Rows)+length(Raised)+length(Defaults),length(Errors),Peaks]).

keys() -> [min_heap_size,min_bin_vheap_size].
invalid() -> [-1, 1.0, bad, [], {1}, 1 bsl 59].

commands() ->
    [major,{change,min_heap_size,2000},{change,min_bin_vheap_size,200000},major,
     retain_local,major,minor,inspect,
     {change,min_heap_size,0},{change,min_bin_vheap_size,0}, major, major, inspect,
     release,major,major] ++
    lists:append([[{change,K,V}||V<-[0,233,234,2586,2587,46422,46423]] ++
                  [major] ++ [{change,K,V}||V<-invalid()] || K<-keys()]) ++
    [{change,min_heap_size,2000},{change,max_heap_size,1000},{change,min_heap_size,0},
     {change,min_bin_vheap_size,0},major].

worker(Opts,Commands) ->
    {P,M}=spawn_opt(dynamic_minimum,worker,[self()],[monitor|Opts]),
    receive ready -> ok after 5000 -> error(start) end,
    Rows=[{C,request(P,C),snapshot(P)} || C<-[start|Commands]],
    P ! stop,
    receive {'DOWN',M,process,P,normal} -> Rows after 5000 -> error(stop) end.

request(_,start) -> ready;
request(_,{default,Key,Val}) -> erlang:system_flag(Key,Val);
request(P,retain) -> request(P,{retain,binary:copy(<<37>>,4096)});
request(P,C) ->
    P ! C,
    receive {reply,Reply} -> Reply after 5000 -> error({timeout,C}) end.

snapshot(P) ->
    wait(P,5000),
    [{min_heap_size,H},{min_bin_vheap_size,B},{heap_size,Size},
     {garbage_collection,Policy},{garbage_collection_info,GC}]=
        process_info(P,keys()++[heap_size,garbage_collection,garbage_collection_info]),
    H=proplists:get_value(min_heap_size,Policy),
    B=proplists:get_value(min_bin_vheap_size,Policy),
    Size=proplists:get_value(heap_block_size,GC),
    {H,B,Size,proplists:get_value(bin_vheap_block_size,GC),
     proplists:get_value(bin_old_vheap_block_size,GC),proplists:get_value(bin_vheap_size,GC),
     proplists:get_value(bin_old_vheap_size,GC),proplists:get_value(old_heap_size,GC)}.

wait(_,0) -> error(active);
wait(P,N) ->
    case process_info(P,status) of
        {status,waiting} -> ok;
        {status,_} -> erlang:yield(),wait(P,N-1)
    end.

outcome(K,V) ->
    {P,M}=spawn_monitor(erlang,process_flag,[K,V]),
    receive {'DOWN',M,process,P,{badarg,Stack}} -> {error,badarg,Stack}
    after 5000 -> error({invalid,K,V}) end.

peak(Max) ->
    {P,M}=spawn_opt(dynamic_minimum,worker,[self()],
                    [monitor,{max_heap_size,#{size=>Max,kill=>true,error_logger=>false}}]),
    receive ready -> ok after 5000 -> error(start) end,
    {ok,233}=request(P,{change,min_heap_size,4000}),
    P ! major,
    receive
        {'DOWN',M,process,P,killed} -> killed;
        {reply,true} ->
            P ! stop,
            receive {'DOWN',M,process,P,normal} -> normal after 5000 -> error(down) end
    after 5000 -> error(peak) end.
