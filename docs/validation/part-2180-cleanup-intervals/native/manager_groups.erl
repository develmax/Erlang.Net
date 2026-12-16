-module(manager_groups).
-export([boot/1, accept/2, identify/0, pipeline/1, query/1, remember/2, audit/3]).
-record(entry,{owner}).
remember(K,V) -> put(K,V).
response({raise,X}) -> throw(X);
response(X) -> X.
boot([Who,Arg]) ->
    ?MODULE:remember(phase,starting),
    case (catch response(Arg)) of
        {ready,R} -> {done,R#entry{owner=Who}};
        {failed,Reason} -> {retry,Reason};
        Else -> {miss,Else}
    end.

audit(A,B,C) -> put(audit,{A,B,C}), get(answer).
accept(A,B) ->
    case ?MODULE:audit(A,mid,B) of
        fine -> fine;
        Other -> reject({denied,Other})
    end.
identify() ->
    case ?MODULE:audit(a,b,self()) of
        fine -> fine;
        Other -> reject({refused,Other})
    end.
reject(X) -> throw({trace,X}).

pick(Key,Opts,Default) -> maps:get(Key,Opts,Default).
fallback() -> get(fallback).
query(Opts) ->
    X = pick(x,Opts,1),
    Y = pick(y,Opts,2),
    Z = pick(z,Opts,3),
    Parts = [{x,X},{y,Y},{z,Z}],
    A = pick(a,Opts,four),
    B = pick(b,Opts,five),
    {found,C} = fallback(),
    D = pick(d,Opts,C),
    Rest = [{a,A},{b,B},{more,[{one,D},{two,D}]}],
    {D,Parts,Rest}.
pipeline(Opts) ->
    {K,Parts,Rest} = query(Opts),
    ?MODULE:remember(K,Parts),
    store_rest(Rest),
    finish(),
    {done,#entry{}}.
store_rest(Rest) -> put(rest,Rest).
finish() -> put(phase,finished).
