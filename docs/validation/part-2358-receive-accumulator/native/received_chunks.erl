-module(received_chunks).
-export([read/2,mixed/2,other/2]).
read(A,B) ->
    Opts=[one,two,three],
    Key=tag({k,A},[{item,B}|Opts]),
    announce(Key),
    collect(Key,<<>>).
tag(X,Y) -> {X,Y}.
announce(X) -> self() ! {seen,X}.
collect(Key,Acc) ->
    receive
        {Key,{part,Bin}} -> collect(Key,<<Acc/binary,Bin/binary>>);
        {Key,{done,0}} -> {ok,Acc};
        {Key,{done,Code}} -> {failed,{code,Code,Acc}}
    end.
mixed(K,Acc) ->
    receive
        {K,{part,Chunk}} -> mixed(K,<<Acc/binary,Chunk/binary>>);
        {K,{done,0}} -> {ok,Acc};
        {K,{done,S}} -> {failed,{code,S,Acc}}
    end.
other(A,B) ->
    Opts=[one,two,three],
    Key=tag({k,A},[{item,B}|Opts]),
    announce(Key),
    mixed(Key,<<>>).
