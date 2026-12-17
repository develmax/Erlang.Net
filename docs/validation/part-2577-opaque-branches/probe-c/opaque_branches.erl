-module(opaque_branches).
-export([upper/1,pick/1,choose/1,typed/1,keep/1]).
upper(L) -> lists:map(fun letter/1,L).
letter(X) when X >= 97, X =< 122 -> X+65-97;
letter(X) -> X.
pick(L) -> lists:map(fun(X) -> Y=filename:rootname(X), case filelib:is_file(Y) of true -> Y; false -> Y ++ ".ok" end end,L).
choose(L) -> lists:foldl(fun(X,A) -> case filelib:is_file(X) of true -> [X|A]; false -> A end end,[],L).
typed(L) -> lists:map(fun boxed/1,L).
boxed(X) -> {X}.
keep(L) -> lists:map(fun(X) -> case filelib:is_file(X) of true -> X; false -> none end end,L).
