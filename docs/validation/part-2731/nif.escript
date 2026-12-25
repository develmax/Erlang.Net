#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main(_) ->
    [check(F,badarg) || F <- [<<0>>,<<255,0,254>>,<<97,0>>]],
    [check(F,load_failed) || F <- [<<255>>,"D:absent_erlnet_2731","/absent_erlnet_2731"]].

check(F,Expected) ->
    Result=try erlang:load_nif(F,[]) of
        {error,{Category,_}} -> Category
    catch error:badarg:Stack ->
        [{erlang,load_nif,[F,[]],Info}|_]=Stack,
        {error_info,#{module:=erl_erts_errors}}=lists:keyfind(error_info,1,Info),
        badarg
    end,
    Expected=Result,
    io:format("~w ~w~n",[F,Result]).
