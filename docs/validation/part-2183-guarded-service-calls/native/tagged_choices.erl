-module(tagged_choices).
-export([choose/1,project/1,test/1,first/0,public/1]).
project(X) -> X.
choose(X) ->
    case ?MODULE:project(X) of
        {value,V} -> V;
        {failed,missing} -> error(no_value)
    end.
test(X) -> put(history,[X|get(history)]), get(X).
first() ->
    Inputs = [one,two],
    search(Inputs).
search([H|T]) ->
    case ?MODULE:test(H) of
        true -> H;
        false -> search(T)
    end;
search([]) -> exhausted.
public([H|T]) ->
    case ?MODULE:test(H) of
        true -> H;
        false -> public(T)
    end;
public([]) -> not_found.
