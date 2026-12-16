-module(beam_grouped_cursor).
-export([closed/1, open/1, step/1, unknown/1, projected/2, passthrough/2]).
closed(X) -> case pick(X) of fast -> fast; slow -> flag(X) end.
pick(true) -> fast;
pick(_) -> slow.
flag(X) -> X.

open(X) -> case X of fast -> fast; slow -> flag(X) end.

step(Items) -> walk([{Items,context}], lists:member(check, [check]), state).
walk([{[],_}|Rest], B, S) -> walk(Rest, B, S);
walk([{[H|T],A}|Rest], B, S) ->
    case decide(flag(H), B, S, A) of
        abort -> abort;
        _ -> walk([{T,A}|Rest], B, S)
    end;
walk([], _, _) -> done.

unknown(Candidates) -> scan(Candidates, true, state).
scan([{[],_}|Rest], B, S) -> scan(Rest, B, S);
scan([{[H|T],A}|Rest], B, S) ->
    case decide(flag(H), B, S, A) of
        abort -> abort;
        _ -> scan([{T,A}|Rest], B, S)
    end;
scan([], _, _) -> done.

decide(H, _, _, _) -> H.

projected(X, Values) -> project(X, lists:member(skip, Values), a, Values).
project(_, true, _, _) -> skipped;
project(X, false, A, V) ->
    notify(ready, [X]),
    case build(X, [left, right | V]) of
        T when is_tuple(T), element(1, T) == ok ->
            consume(element(2,T), A, V);
        _ -> rejected
    end.

passthrough(X, V) ->
    case build(X, V) of
        {ok, _} -> ok;
        Other -> Other
    end.

notify(_, _) -> ok.
build(X, _) -> X.
consume(P, A, V) -> {P,A,V}.
