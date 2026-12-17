-module(first_use).
-export([finish/3,unpack/1,early/1,sequence/1]).
finish({info,_,_,_,Pending},New,Result) ->
    {Result,Pending ++ reverse(New)}.
reverse(L) -> lists:reverse(L).
unpack({entry,_,Client}=Info) ->
    {Client,first(Info)}.
early({entry,Subject,Client}) ->
    {Client,first(Subject)}.
sequence({entry,Subject,Client}) ->
    {Client,first(Subject),first(Client)}.
first(I) -> erlang:phash2(I).
