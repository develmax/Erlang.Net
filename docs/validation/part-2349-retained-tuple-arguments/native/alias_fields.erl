-module(alias_fields).
-export([pack/1,keep/1,isolated/1,unpack/1]).
pack({entry,_,Client}=Info) ->
    collect([Client,first(Info),second(Info)]).
keep({entry,_,Client}=Info) ->
    {Client,first(Info),second(Info)}.
isolated({entry,Subject,Client}) ->
    {Client,first(Subject),second(Subject)}.
unpack({entry,_,Client}=Info) ->
    {Client,first(Info)}.
first(I) -> erlang:phash2(I).
second(I) -> erlang:term_to_binary(I).
collect(Items) -> list_to_tuple(Items).
