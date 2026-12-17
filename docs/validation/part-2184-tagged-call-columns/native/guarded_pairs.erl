-module(guarded_pairs).
-export([shape/1, route/4, repeated/4]).
shape({data,{Object,Side}}) when tuple_size(Object) =:= 1 ->
    Result = convert(Object), {Side,Result};
shape({data,{Object,Side}}) when erlang:tuple_size(Object) =:= 3 ->
    Result = convert(Object), {Side,Result};
shape({absent,_}) -> {-7,"missing"}.
convert(Object) -> put(converted,Object), {wrapped,Object}.
route(basic,A,B,C) -> unchanged(A,B,[],unset,C);
route({basic,Opts},A,B,C) -> unchanged(A,B,Opts,unset,C);
route({special,Opts},A,B,C) ->
    {Remaining,Extra} = case proplists:get_value(one,Opts,absent) of
        absent -> {Opts,[]};
        Item -> {proplists:delete(one,Opts),[{one,Item}]}
    end,
    changed(A,B,unset,Remaining,C,Extra).
repeated(basic,A,B,C) -> unchanged(A,B,[],unset,C);
repeated({basic,Opts},A,B,C) -> unchanged(A,B,Opts,unset,C);
repeated({special,Opts},A,B,C) ->
    {Remaining,Extra} = case proplists:get_value(one,Opts,absent) of
        absent -> {Opts,[]};
        Item -> {proplists:delete(one,Opts),[{one,Item}]}
    end,
    changed(A,B,Extra,Remaining,C,Extra).
unchanged(A,B,L,D,C) -> {A,B,L,D,C}.
changed(A,B,D,L,C,E) -> {A,B,D,L,C,E}.
