-module(payload_order).
-export([forward/2, using/2, wrong/2, continuation/3, wrap/2]).
forward(X,Y) ->
    case lookup(X) of
        {ok,P} -> call(P,{arg,Y});
        Error -> Error
    end.
using(X,Y) ->
    case lookup(X) of
        {ok,P} -> call(P,{P,Y});
        Error -> Error
    end.
wrong(X,Y) ->
    case lookup(X) of
        {ok,P} when is_atom(P) -> call(P,{arg,Y});
        Error -> Error
    end.
lookup(Key) -> erlang:get(Key).
call(A,B) -> {A,B}.
continuation(A,B,C) ->
    later(fun Next() -> later(Next,A,B,C) end,A,B,C).
later(F,A,B,C) -> {F,A,B,C}.
wrap(A,B) -> later(fun() -> B end,A,B,b).
