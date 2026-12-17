-module(callback_ordinals).
-export([chain/2,prefix/2,late/2,plain/2]).
chain(L,K) ->
 A=lists:map(fun({X,Y})-> {Y,X} end,L),
 B=lists:filter(fun({X,_})-> X =/= skip end,A),
 lists:map(fun({X,Y})-> {X,Y,K} end,B).
prefix(L,K) ->
 A=[{Y,X} || {X,Y} <- L],
 lists:map(fun({X,Y})-> {X,Y,K} end,A).
late(L,K) ->
 A=lists:map(fun({X,Y})-> {X,Y,K} end,L),
 [{Y,X,Z} || {X,Y,Z} <- A].
plain(L,K) ->
 A=lists:map(fun(X)-> {X,X} end,L),
 B=lists:map(fun(X)-> X end,A),
 lists:map(fun({X,Y})-> {X,Y,K} end,B).
