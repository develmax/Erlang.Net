#!/usr/bin/env escript
%%! +S 2:2 +A 2
%% SPDX-License-Identifier: Apache-2.0
-mode(compile).
main([Output]) ->
    "29" = erlang:system_info(otp_release),
    Algs = [exs64,exsplus,exsp,exsss,exs1024,exs1024s,exrop,exro928ss,dummy,default],
    Rows = [{Alg,episode(Alg)} || Alg <- Algs],
    ok = file:write_file(Output,term_to_binary(Rows,[deterministic]),[exclusive]),
    io:format("~p process and ETF state transfer episodes~n",[length(Rows)]).

episode(Alg) ->
    erase(rand_seed),
    Parent = self(),
    {Creator,Monitor} = spawn_monitor(fun() ->
        undefined = rand:export_seed(),
        State = rand:seed(Alg,{13,17,19}),
        true = erlang:garbage_collect(),
        State = get(rand_seed),
        Parent ! {ready,State,term_to_binary(State)}
    end),
    receive {'DOWN', Monitor, process, Creator, normal} -> ok
    after 5000 -> exit(no_exit)
    end,
    receive {ready,Original,Encoded} ->
        undefined = rand:export_seed(),
        Original = binary_to_term(Encoded),
        Original = rand:seed_s(Alg,{13,17,19}),
        {Handler,Raw} = Original,
        Next = maps:get(next,Handler),
        Info = erlang:fun_info_mfa(Next),
        {type,local} = erlang:fun_info(Next,type),
        Step = Next(Raw),
        {Sample,Updated} = rand:uniform_s(1000000,Original),
        Export = rand:export_seed_s(Updated),
        Original = rand:seed(Original),
        Sample = rand:uniform(1000000),
        Export = rand:export_seed(),
        _ = rand:seed(exsp,-1),
        Updated = rand:seed(binary_to_term(term_to_binary(Export))),
        true = erlang:garbage_collect(),
        Final = rand:uniform(),
        {Final,_} = rand:uniform_s(Updated),
        {Info,Step,Sample,Export,Final,rand:export_seed()}
    after 5000 -> exit(no_state)
    end.
