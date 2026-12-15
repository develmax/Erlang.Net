-module(branch_inputs).
-export([select/2,check/1,open/2,guarded/2]).
select([],B) -> select([0],B);
select(A,[]) -> select(A,[0]);
select(A,B) ->
    L = ordsets:intersection(ordsets:from_list(A),ordsets:from_list(B)),
    case lists:member(key,L) of
        true -> found;
        false when L == [] -> none;
        false -> hd(L)
    end.
check(L) ->
    case lists:prefix([key],L) of
        false -> miss;
        true when L == [key] -> one;
        true -> many
    end.
open(F,L) ->
    case F(L) of
        true -> ok;
        false when L == [] -> empty;
        false -> no
    end.
guarded(L,Flag) ->
    case lists:member(key,L) of
        true when Flag -> yes;
        false when L == [] -> empty;
        false -> no
    end.
