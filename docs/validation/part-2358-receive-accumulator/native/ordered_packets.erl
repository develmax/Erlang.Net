-module(ordered_packets).
-on_load(start/0).
-export([read/2,mixed/2,other/2]).
start() -> ok.
read(A,B) ->
    Opts=[one,two,three],
    Key=tag({k,A},[{item,B}|Opts]),
    announce(Key),
    collect(Key,<<>>).
tag(X,Y) -> {X,Y}.
announce(X) -> self() ! {seen,X}.
collect(Key,Acc) ->
    receive
        {Key,{add,Bin}} -> collect(Key,<<Acc/binary,Bin/binary>>);
        {Key,{stop,0}} -> {ok,Acc};
        {Key,{stop,Code}} -> {failed,{code,Code,Acc}}
    end.
mixed(K,Acc) ->
    receive
        {K,{add,Chunk}} -> mixed(K,<<Acc/binary,Chunk/binary>>);
        {K,{stop,0}} -> {ok,Acc};
        {K,{stop,S}} -> {failed,{code,S,Acc}}
    end.
other(A,B) ->
    Opts=[one,two,three],
    Key=tag({k,A},[{item,B}|Opts]),
    announce(Key),
    mixed(Key,<<>>).
