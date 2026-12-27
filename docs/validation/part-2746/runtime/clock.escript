#!/usr/bin/env escript
%%! +S 2:2 +A 1
-mode(compile).

main([Path]) ->
    Dates = [{{Year,Month,1},{0,0,0}} || Year <- [2003,2013,2025], Month <- [1,7]],
    Rows = [{F,A,apply(erlang,F,A)} || Date <- Dates, {F,A} <-
        [{universaltime_to_localtime,[Date]}, {localtime_to_universaltime,[Date]} |
         [{localtime_to_universaltime,[Date,Dst]} || Dst <- [undefined,false,true]]]],
    30 = length(Rows),
    ok = file:write_file(Path,term_to_binary(Rows),[exclusive]).
