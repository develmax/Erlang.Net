#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main(_) ->
    A = binary_to_term(term_to_binary({1 bsl 132,3.125,[42]})),
    B = binary_to_term(term_to_binary(A)),
    P = {A,A,B},
    true = erlang:garbage_collect(),
    check(P),
    true = erlang:garbage_collect(self(),[{type,minor}]),
    check(P),
    true = erlang:garbage_collect(),
    check(P).
check({X,Y,Z}=P) ->
    true = erts_debug:same(X,Y),
    false = erts_debug:same(X,Z),
    true = (X =:= Z),
    io:format("~w ~w~n",[erts_debug:size(P),erts_debug:flat_size(P)]).
