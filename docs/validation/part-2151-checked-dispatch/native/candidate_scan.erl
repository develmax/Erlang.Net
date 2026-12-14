-module(candidate_scan).
-export([choose/3]).
choose(_, [], none) -> missing;
choose(_, [], Best) -> {chosen,Best};
choose(S,[[Name]|Rest],Best) ->
    case re:run(S,Name,[{capture,first}]) of
        {match,_} when Best =:= none -> choose(S,Rest,Name);
        {match,[{_,N}]} when N > length(Best) -> choose(S,Rest,Name);
        {match,_} -> choose(S,Rest,Best);
        nomatch -> choose(S,Rest,Best)
    end.
