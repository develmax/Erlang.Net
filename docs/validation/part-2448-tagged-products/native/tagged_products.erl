-module(tagged_products).
-export([run/3,check/2]).
-record(item,{key,owner,metadata}).
run(T,Label,Input) ->
    case Input of
        {a,X,Y,Z} ->
            K=1, {ok,#item{key={alpha,Label},owner=X,metadata=[{key,{alpha,Label}},{k,K},{other,Y},{value,Z}]}};
        {b,X,_,Z} ->
            K=2, {ok,#item{key={beta,Label},owner=X,metadata=[{key,{beta,Label}},{k,K},{other,X},{value,Z}]}};
        {c,X,Y,Z} ->
            K=3, {ok,#item{key={gamma,Label},owner=Y,metadata=[{key,{gamma,Label}},{k,K},{other,X},{value,Z}]}};
        _ -> erlang:put(last,[bad,T]), false
    end.
check(T,I) ->
    case I of
        {a,T,Y} -> {T,Y};
        {b,X,X} -> {X,X};
        {c,X,Y} when is_list(X) -> {X,Y};
        _ -> erlang:put(last,[bad,T]), false
    end.
