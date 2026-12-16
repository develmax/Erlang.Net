-module(projected_trim).
-export([run/2,keep/2]).
run(P,L) ->
    case lists:member(read,L) of
        true ->
            {ok,Body}=fetch(P++[last]),
            [first]++binary_to_list(Body)++[last];
        false -> none
    end.
keep(P,L) ->
    case lists:member(read,L) of
        true ->
            {ok,Body}=fetch(P++[last]),
            {binary_to_list(Body),Body};
        false -> none
    end.
fetch([bad,last]) -> missing;
fetch(L) -> put(last,L),{ok,<<42>>}.
