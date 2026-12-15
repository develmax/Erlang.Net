-module(branch_fields).
-export([check/2]).
-record(store,{a,b,items,c,d}).
check(K,S) when is_atom(K) ->
    proplists:get_value(K,S#store.a) orelse
        check(name(K),S);
check(K,S) ->
    proplists:get_value(lists:reverse(K),S#store.b) orelse
        compare(lists:reverse(S#store.c),K).
compare(A,B) -> A =:= B.
name(K) -> atom_to_list(K).
