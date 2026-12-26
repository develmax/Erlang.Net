-module(nul_probe).
-export([run/0]).

run() ->
    [badarg, badarg, badarg, load_failed] =
        [probe(Name) || Name <- [<<"missing_2736",0,"tail">>, <<0>>,
                                 <<233,0,255>>, <<"missing_2736">>]],
    io:format("NUL cases and missing-file control passed~n").

probe(Name) ->
    try erlang:load_nif(Name, 0) of
        {error, {Reason, _}} -> Reason
    catch
        error:badarg -> badarg
    end.
