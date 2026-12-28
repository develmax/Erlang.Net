#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1
-mode(compile).

main([Integrated]) ->
    Folder = filename:dirname(escript:script_name()),
    Final = load(filename:join(Folder, "expected.etf")),
    Final = load(Integrated),
    323 = length(Final),
    Initial = lists:sublist(Final, 289),
    compare(filename:join(Folder, "before-start.etf"), Initial, 90),
    compare(filename:join(Folder, "before-parent.etf"), Final, 20).

load(Path) ->
    {ok, Bytes} = file:read_file(Path),
    binary_to_term(Bytes).

compare(File, Expected, Count) ->
    Got = load(File),
    Checks = lists:zip(Expected, Got),
    true = lists:all(fun({{K,_},{K,_}}) -> true; (_) -> false end, Checks),
    Errors = [{I,F,A,Kind} ||
        {I, {{{F,A,Kind,_,_},Oracle}, {_,Actual}}} <- lists:enumerate(0, Checks),
        Oracle =/= Actual],
    Count = length(Errors),
    [io:format("~B ~B ~s ~B ~s~n", [length(Expected),I,F,A,Kind]) ||
        {I,F,A,Kind} <- Errors].
