#!/usr/bin/env escript
-mode(compile).

main([Reference,Observed]) ->
    validate(otp,read(Reference)),
    validate(runtime,read(Observed)),
    io:format("ok samples=32 visible_to_self=32 unpublished=32 published_after_yield=32~n").

read(Path) ->
    {ok,Bytes}=file:read_file(Path),
    binary_to_term(Bytes).

validate(Source,Samples) ->
    32=length(Samples),
    lists:foreach(fun(Row)->
        try
            {{R0,E0},{P0,P1,P2},{R0,0},{E0,0},{R1,DR},{E1,DE}}=Row,
            true=lists:all(fun(N)->is_integer(N) andalso N>=0 end,[R0,E0,P0,P1,P2,R1,DR,E1,DE]),
            true=(P1-P0>=37),true=(P2>=P1),
            DR=R1-R0,DE=E1-E0,
            true=(DR>=37),true=(DE>=37)
        catch C:E:S->erlang:raise(C,{Source,E,Row},S) end
    end,Samples).
