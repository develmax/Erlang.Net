-module(index_fields).
-export([start/3,collect/2,first/1,last/1]).
start(Keys,Items,Config) when is_list(Config) ->
    Data=index_fields:collect(Items,Config),
    Rows=read(Keys,length(Items)*8-1),
    join(Rows,Data);
start(Keys,Items,N) when is_integer(N) ->
    start(Keys,Items,lists:duplicate(N,8)).
collect(A,B) -> {A,B}.
read(Keys,N) -> [bounds(K,N) || K <- Keys].
bounds([K],N) ->
    {index_fields:first(K band 128),
     index_fields:last(K band 64),
     N-(K band 63)}.
first(X) -> X.
last(X) -> X.
join(A,B) -> {A,B}.
