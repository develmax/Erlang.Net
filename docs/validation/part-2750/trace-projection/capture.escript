#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1
-mode(compile).
main([Output]) ->
    erlang:system_flag(backtrace_depth,8),
    Inputs = [ok,{throw,{error,reason}},{throw,other},{exit,why},{fail,broken},
              {throw,{error,[]}}, {throw,{not_error,[]}}, {fail,#{reason => [a,b|c]}}],
    Cases = [{Input,Token,run(Input,Token)} || Input <- Inputs,Token <- [token,{payload,lists:seq(1,32)}]],
    ok = file:write_file(Output,term_to_binary(Cases,[deterministic])),
    io:format("~p: ~0p~n",[length(Cases),lists:nth(5,Cases)]).
run(Input,Token) ->
    case trace_projection:run(Input,Token) of
        {caught,C,R,Stack,Token} ->
            Guest = lists:takewhile(fun({M,_,_,_}) -> M =:= trace_projection end,Stack),
            2 = length(Guest),
            {caught,C,R,Guest,Token};
        Result -> Result
    end.
