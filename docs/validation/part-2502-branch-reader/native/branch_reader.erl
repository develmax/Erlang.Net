-module(branch_reader).
-export([run/1,keep/1]).
-record(state,{mode,pending,closed=false}).
run(#state{mode=M,pending=P}=S) ->
    case ready(M) of
        true -> {stop,S#state{closed=true}};
        false ->
            lists:foreach(fun({K,V}) -> erlang:put(K,V) end,queue:to_list(P)),
            {wait,S#state{pending=queue:new(),closed=true}}
    end.
keep(#state{mode=M,pending=P}) ->
    case ready(M) of
        true -> [];
        false -> queue:to_list(P)
    end.
ready(M) -> M =:= done.
