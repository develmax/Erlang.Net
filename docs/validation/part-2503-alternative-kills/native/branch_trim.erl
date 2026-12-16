-module(branch_trim).
-export([run/1,keep/1]).
run(L) ->
    A = lists:reverse([a]),
    B = lists:append(A,L),
    case lists:member(b,B) of
        true -> B;
        false ->
            C = lists:reverse(lists:sort([b,a])),
            D = lists:append(C,L),
            true = lists:member(b,D),
            D
    end.
keep(L) ->
    B = lists:append([a],L),
    case lists:member(b,B) of
        true -> B;
        false -> lists:append(lists:reverse(B),L)
    end.
