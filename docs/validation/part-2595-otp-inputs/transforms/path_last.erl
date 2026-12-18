-module(path_last).
-export([parse_transform/2]).
parse_transform([{function,F,value,0,[{clause,C,[],[],[{integer,I,41}]}]}|T], O) ->
    [{function,F,value,0,[{clause,C,[],[],[{integer,I,42}]}]}|T];
parse_transform([H|T], O) -> [H|parse_transform(T,O)];
parse_transform([], _) -> [].
