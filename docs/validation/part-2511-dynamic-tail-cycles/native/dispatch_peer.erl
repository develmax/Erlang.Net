-module(dispatch_peer).
-export([port/1,getstat/2,token_tag2string/2,collect/3]).
port(S) -> {port,S}.
getstat(S,Opts) -> {stats,S,Opts}.
token_tag2string(Tag,V) -> {Tag,V}.
collect(Tab,Pos,Obj) -> {Tab,Pos,Obj}.
