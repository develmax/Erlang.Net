#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1
-mode(compile).

main([Dir]) ->
    Parent = self(),
    {Pid, Ref} = spawn_monitor(fun() ->
        Calls = program(),
        Results = [apply(erlang, Name, Arguments) || {Name, Arguments} <- Calls],
        Parent ! {self(), Calls, Results}
    end),
    receive
        {Pid, Calls, Results} ->
            ok = file:write_file(filename:join(Dir,"input.etf"), term_to_binary(Calls)),
            ok = file:write_file(filename:join(Dir,"expected.etf"), term_to_binary(Results)),
            io:format("calls ~w~n", [length(Calls)])
    after 15000 -> error(capture_timeout)
    end,
    receive {'DOWN',Ref,process,Pid,normal} -> ok after 5000 -> error(termination_timeout) end.

program() ->
    [{erase, []}] ++ lists:append([
        [{put,[K,1]}, {put,[I,1]}] ++ snapshot() ++ [{erase, []}] ++
        [{put,[I,1]}, {put,[K,1]}] ++ snapshot() ++ [{erase, []}]
        || I <- lists:seq(0,7), K <- [8, 8 + I]
    ]) ++ lists:append([
        grow(Keys) ++ shrink(Keys) ++ [{erase, []}] ++ snapshot()
        || Keys <- [lists:seq(0,39),lists:seq(39,0,-1),[I*32 || I<-lists:seq(0,39)]]
    ]).

grow(Keys) ->
    [A,B,C|_] = Keys,
    lists:append([[{put,[K, K rem 3]}] ++ snapshot() || K <- Keys]) ++
    lists:append([[{put,[K,V]}] ++ snapshot() || K <- [A,B,C], V <- [1, 1.0, {nested,[K,42]}, 1]]) ++
    [{garbage_collect, []}] ++ snapshot().

shrink(Keys) ->
    lists:append([[{erase,[K]}] ++ snapshot() || K <- Keys]).

snapshot() ->
    [{get,[]}, {get_keys, []}, {get_keys,[1]}, {get_keys,[1.0]}].
