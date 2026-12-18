-module(path_helper).
-on_load(init/0).
-export([rewrite/2]).
rewrite([{integer,A,1}|Tail], O) -> [{integer,A,41}|rewrite(Tail,O)];
rewrite([H|T], O) -> [rewrite(H,O)|rewrite(T,O)];
rewrite(T, O) when is_tuple(T) -> list_to_tuple(rewrite(tuple_to_list(T), O));
rewrite(T, _) -> T.

init() -> erlang:error(rejected).
