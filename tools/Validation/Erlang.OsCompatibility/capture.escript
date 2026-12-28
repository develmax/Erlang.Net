#!/usr/bin/env escript
%%! +S 2:2 +A 2
-mode(compile).

main([Output]) ->
    {ok, Version} = file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(Version),
    {win32, nt} = os:type(),
    ok = logger:set_primary_config(level, emergency),
    Exports = lists:sort([{F,A} || {F,A} <- os:module_info(exports), F =/= module_info]),
    Cases = [{portable, rows(portable())}, {windows, rows(windows())}],
    All = lists:append([Rows || {_,Rows} <- Cases]),
    Bad = length([Reason || {_,_,{error,Reason,_}} <- All]),
    io:format("~p signatures, ~p results, ~p exceptions~n", [length(Exports),length(All)-Bad,Bad]),
    ok = file:write_file(Output,term_to_binary({Exports,Cases},[deterministic]),[exclusive]).

rows(Calls) -> [{F,A,observe(F,A)} || {F,A} <- Calls].

observe(F,Args) ->
    try apply(os,F,Args) of Value -> {ok,Value}
    catch error:_ ->
        {Pid,Ref} = spawn_monitor(os,F,Args),
        receive
            {'DOWN',Ref,process,Pid,{Reason,[_|_]=Stack}} -> {error,Reason,Stack};
            {'DOWN',Ref,process,Pid,Other} -> error({unexpected_exit,F,Args,Other})
        after 5000 -> error({timeout,F})
        end
    end.

portable() ->
    V = "ERLANG_DOTNET_OS_2921_TEST",
    [{unsetenv,[V]}, {getenv,[V]}, {getenv,[V,missing]},
     {getenv,[V,#{nested => [<<1,2>>,test]}]}, {putenv,[V,"first=second"]},
     {getenv,[V]}, {getenv,[V,none]}, {putenv,[V,[16#410,16#411]]},
     {getenv,[V]}, {unsetenv,[V]}, {getenv,[V]}] ++
    [{F,[Unit]} || F <- [perf_counter,system_time], Unit <- [bad,0,-1,[],{},1.5,<<"second">>]] ++
    [{cmd,[C]} || C <- [42,1.2,<<>>,#{},[bad],[-1],[65|bad],[0,65],[0,[0],65],[[0,65]],[65,[0,1]]]] ++
    [{cmd,[42,O]} || O <- [#{},#{max_size => 0},#{exception_on_failure => true},wrong,[],1,<<>>]] ++
    [{find_executable,[Name,[]]} || Name <- [42,#{},1.0,{},<<1:3>>]].

windows() ->
    V = "ERLANG_DOTNET_OS_2921_CASE",
    [{type,[]},{unsetenv,[V]},{putenv,[V,"UPPER"]},{getenv,[string:lowercase(V)]},
     {putenv,[string:lowercase(V),"lower"]},{getenv,[V]},
     {putenv,[V,""]},{getenv,[V]},{getenv,[V,missing]},
     {unsetenv,[V]},{getenv,[V]}] ++
    [{F,[K]} || F <- [getenv,unsetenv], K <- [bad,[],42,<<>>,[$a,0,$b],[0],[-1],[1|bad]]] ++
    [{getenv,[K,missing]} || K <- [bad,[],42,<<>>,[$a,0,$b],[0],[-1],[1|bad]]] ++
    [{putenv,[V,Value]} || Value <- [bad,1,<<>>,[0],[$a,0,$b],[-1],[1|bad]]] ++
    [{putenv,[K,"test"]} || K <- [bad,[],42,<<>>,[$a,0,$b],[0],[-1],[1|bad]]] ++
    [{unsetenv,[V]}] ++
    [{set_signal,[Signal,Option]} || Signal <- [sighup,sigterm,invalid,42],
                                     Option <- [ignore,handle,default,invalid,1]] ++
    [{find_executable,[Path,[]]} || Path <- [<<"C:/os-test-missing">>,<<"C:os-test">>,<<"/root">>]].
