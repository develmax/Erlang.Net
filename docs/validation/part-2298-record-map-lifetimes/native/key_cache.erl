-module(key_cache).
-export([run/3, fresh/2]).
-record(cache,{entries=#{},seen=[],temp=none}).
run(Kind,Parts,M) -> lookup(Kind,Parts,#cache{entries=M}).
lookup(Kind,Parts,#cache{entries=Map}=State) ->
    case key(Parts,[],Kind,8) of
        {ok,K} ->
            case Map of
                #{K:=pending} -> create(K,State);
                #{K:=V} -> {V,State};
                #{} -> error
            end;
        error -> error
    end.
key([H|T],A,K,N) when N>0 -> key(T,[H|A],K,N-1);
key([],A,K,_) -> {ok,[K|A]};
key(_,_,_,_) -> error.
create(K,#cache{entries=M}=State) ->
    Counter=get(sequence),
    Name=list_to_atom("id" ++ integer_to_list(Counter)),
    put(sequence,Counter+1),
    {Name,State#cache{entries=maps:put(K,Name,M)}}.
fresh(K,#cache{entries=M}=State) ->
    Counter=get(sequence),
    Name=list_to_atom("var" ++ integer_to_list(Counter)),
    put(sequence,Counter+1),
    {Name,State#cache{entries=maps:put(K,Name,M)}}.
