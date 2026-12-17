-module(membership_rows).
-export([keys/1,unknown/1]).
keys(Rows) -> [K || {K,_,Flags} <- Rows, lists:member(enabled,Flags)].
unknown(Rows) -> [K || {K,_,Flags} <- Rows, erlang:get(Flags)].
