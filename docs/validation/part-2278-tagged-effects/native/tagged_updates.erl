-module(tagged_updates).
-export([note/2,change/2]).
note({add,K,_},State) ->
    erlang:put(key,{atom_to_binary(K,utf8),K}),
    erlang:put(K,{seen,node()}),
    store(K,State),
    {ok,State};
note({drop,K,_},State) ->
    erlang:put(key,atom_to_binary(K,utf8)),
    erlang:put(last,[{{item,K},[],[true]}]),
    {ok,State};
note(_,State) -> {ok,State}.
store(K,V) -> erlang:put(value,{K,V}).
change({add,K},State) when K /= node() ->
    store(K,State),
    {ok,State};
change({add,K,Items},State) ->
    erlang:put(key,[{Item,K} || Item <- Items]),
    {ok,case node() of K -> sets:union(State,sets:from_list(Items)); _ -> State end};
change({drop,K,Items},State) ->
    erlang:put(key,[{{item,K},[list_to_tuple([any,false|[{v,I} || I <- Items]])],[true]}]),
    {ok,case node() of K -> sets:subtract(State,sets:from_list(Items)); _ -> State end};
change(_,State) -> {ok,State}.
