#!/usr/bin/env escript
%%! +S 2:2 -pa .
-mode(compile).

main(_) ->
    "29" = erlang:system_info(otp_release),
    {win32,nt} = os:type(),
    Tests = calendar_SUITE:all(),
    [] = calendar_SUITE:groups(),
    Init = calendar_SUITE:init_per_suite([]),
    Rows = [{Name, test(Name, Init)} || Name <- Tests],
    ok = calendar_SUITE:end_per_suite(Init),
    io:format("~p~n",[Rows]),
    ok = file:write_file("suite.etf", term_to_binary(Rows),[exclusive]).

test(Name, Config) ->
    try apply(calendar_SUITE,Name,[Config]) of
        Value -> {ok,Value}
    catch
        Class:Reason:Stack -> {Class,Reason,hd(Stack)}
    end.
