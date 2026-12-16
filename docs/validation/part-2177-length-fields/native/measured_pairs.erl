-module(measured_pairs).
-export([run/2, relay/3, chain/3, rebound/2, take/3]).
relay(X,Y,Options) ->
    Meta=proplists:get_value(meta,Options,[]),
    Mod=proplists:get_value(receiver,Meta,?MODULE),
    Mod:take(X,Y,Options).
chain(X,Y,Options) ->
    Meta=proplists:get_value(meta,Options,[]),
    Info=proplists:get_value(info,Meta,[]),
    Mod=proplists:get_value(receiver,Info,?MODULE),
    Mod:take(Y,X,Options).
rebound(X,Options) ->
    Meta=proplists:get_value(meta,Options,[]),
    X=proplists:get_value(receiver,Meta,?MODULE),
    X:take(X,X,Options).
take(X,Y,Z) -> {X,Y,Z}.
run(Payload,Params) ->
    Place=proplists:get_value(where,Params,default()),
    Limit=proplists:get_value(limit,Params,19),
    Mode=[read,{kind,raw}],
    {ready,Ref}=begin_read({place,Place},zero,Mode,Limit),
    Packet=wrap(recode(Payload)),
    pushed=push(Ref,Packet),
    {size,<<N:16>>}=measure(Ref,2,Limit),
    {row,Result}=collect(Ref,N,Limit),
    closed=finish(Ref),
    unpack(Result).
default() -> put(step,default), home.
begin_read({place,P},zero,[read,{kind,raw}],L) -> put(step,{open,P,L}), get(initial).
wrap(X) -> {packet,X}.
recode(X) -> {input,X}.
push(R,P) -> put(sent,{R,P}), get(action).
measure(_Ref,2,_L) -> get(size).
collect(R,N,L) -> put(collected,{R,N,L}), get(row).
finish(Ref) -> put(step,{closed,Ref}), get(last).
unpack(Row) -> {read,Row}.
