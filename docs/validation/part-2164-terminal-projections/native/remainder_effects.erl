-module(remainder_effects).
-export([effect/2,write_item/3,guarded/2,bad/1,repeat/2,project/2]).
effect(A,B) ->
    case A rem 4 of
        1 -> ?MODULE:write_item(B,A,1);
        2 -> ?MODULE:write_item(B,A,2), ?MODULE:write_item(B,A,after_call);
        _ -> ?MODULE:write_item(B,A,other)
    end.
write_item(B,A,Tag) -> put(list,[{B,A,Tag}|get(list)]),Tag.
guarded(A,B) when A rem 4 =:= 2 -> B;
guarded(_,_) -> no.
bad(B) -> [?MODULE:write_item(B,A,A) || A <- improper()].
improper() -> [1|bad].
repeat(B,L) -> [?MODULE:write_item(B,A,A) || {A,A} <- L],ok.
project(B,L) -> [?MODULE:write_item(B,A,C) || {A,C} <- L],ok.
