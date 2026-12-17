-module(guarded_cursor).
-export([run/2,finish/3,next/1,record/2,probe/2,seed/0]).
-record(cfg,{key,limit}).
-record(state,{count=0}).
run(Items,Limit) ->
    S = case ?MODULE:seed() of offset -> #state{count=1}; _ -> #state{} end,
    traverse(#cfg{key=q,limit=Limit},S,0,Items).
traverse(#cfg{},#state{},N,none) -> {N,none};
traverse(#cfg{limit=L},#state{count=M},N,I) when L =< N+M ->
    {N,I};
traverse(#cfg{}=C,#state{}=S,N,I) ->
    case ?MODULE:next(I) of
        none -> {N,none};
        {V,T} ->
            emit(C,V),
            traverse(C,S,N+1,T)
    end.
next([]) -> none;
next([A|T]) -> {A,T};
next(Value) -> Value.
emit(#cfg{key=K},V) -> put(K,V).
finish(Key,Keep,Values) when is_atom(Key), is_boolean(Keep) ->
    decide(Key,Keep,Values).
decide(Key,Keep,Values) ->
    ?MODULE:record(Key,Keep),
    case Keep of
        true -> Values;
        false ->
            case ?MODULE:probe(Key,start) of
                false -> Values;
                true ->
                    {_Unused,New} = pair(?MODULE:seed(),Key,ok,Values),
                    ok = ?MODULE:probe(Key,stop),
                    New
            end
    end.
record(Key,Keep) -> put(Key,Keep).
probe(_,Step) -> get(Step).
seed() -> get(seed).
pair(Value,Key,Tag,State) -> {{Key,Tag},[Value|State]}.
