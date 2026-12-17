-module(column_orders).
-export([fallback/1,fetch/2,lookup/1,read/2,guarded/2,call/1,alias/2,choose/2]).
fallback(one) -> shared;
fallback({one,_}) -> shared;
fallback({two,_}) -> call(two).
call(X) -> X.
lookup(X) -> X.
fetch(one, X) ->
    case ?MODULE:lookup(X) of
        {yes, V} -> V;
        {no, _} -> []
    end;
fetch({one,_}, X) -> fetch(one,X);
fetch({two,_}, X) -> call(X).
read(one,V) -> ?MODULE:call(V);
read({one,[]},V) -> ?MODULE:call(V);
read({two,_},V) -> ?MODULE:call({extra,V}).
guarded(one,V) -> ?MODULE:call(V);
guarded({one,_},V) -> ?MODULE:call(V);
guarded({two,_},V) -> catch erlang:exit(V).
alias(one,V) -> V;
alias({one,V},V) -> equal;
alias({two,_},V) -> V.
choose(one,V) -> call(?MODULE:lookup(V));
choose({one,_},V) -> call(?MODULE:lookup(V));
choose({two,_},V) -> call(?MODULE:lookup(V)).
