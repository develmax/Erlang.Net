-module(closure_results).
-export([direct/1,chain/1,typed/1,cycle/1]).
direct(X) -> lists:map(fun(A) -> io_lib:format("~p",[A]) end,X).
chain(X) -> lists:map(fun relay/1,X).
relay(A) -> finish(A).
finish(skip) -> [];
finish(A) -> ordsets:from_list(A).
typed(X) -> lists:map(fun(A) -> {value,A} end,X).
cycle(X) -> lists:map(fun walk/1,X).
walk({next,A}) -> walk(A);
walk(A) -> finish(A).
