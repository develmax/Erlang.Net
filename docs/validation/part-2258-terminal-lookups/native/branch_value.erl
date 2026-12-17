-module(branch_value).
-export([lookup/0,select/2,choose/1,limit/1,other/1,write/2,retain/1,present/2]).
lookup() ->
    case get(token) of
        undefined ->
            V = erlang:make_ref(),
            put(token,V),
            V;
        V -> V
    end.
select(A,B) ->
    case get(flag) of
        yes -> A;
        _ -> B
    end.
choose(#{} = M) -> maps:get(key,M,[]);
choose(V) when is_list(V) -> V;
choose(_) -> [].
limit(#{n := I}) when is_integer(I), 2 =< I -> I;
limit(I) when is_integer(I), 2 =< I -> I;
limit(_) -> none.
other(#{} = M) -> maps:get(key,M,missing);
other(_) -> other.
write(A,B) ->
    case get(saved) of
        A -> erlang:put(saved,B);
        _ -> no
    end.
retain(Key) ->
    case get(Key) of
        undefined ->
            V = erlang:make_ref(),
            put(Key,V),
            V;
        V -> V
    end.
present(Key,_Extra) ->
    case get(Key) of
        undefined -> false;
        _ -> true
    end.
