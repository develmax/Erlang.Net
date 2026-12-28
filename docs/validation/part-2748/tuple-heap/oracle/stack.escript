#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1 +A 1
-mode(compile).

main([Output]) ->
    {ok, Version} = file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(Version),
    "17.1.4" = erlang:system_info(version),
    Source = "apply_tail_stack.erl",
    {ok, M, Code, []} = compile:file(Source,[binary,deterministic,return_errors,return_warnings]),
    {module,M} = code:load_binary(M, Source, Code),
    Beam = filename:join(Output,"apply_tail_stack.beam"),
    ok = file:write_file(Beam, Code, [exclusive]),
    {beam_file,M,_,_,_,Functions} = beam_disasm:file(Beam),
    Instructions = [{F, [I || I <- Body, is_tuple(I),
                               lists:member(element(1,I),[call_ext_only,call_ext_last,call_ext])]}
                    || {function,F,3,_,Body} <- Functions],
    Apply = {extfunc,erlang,apply,3},
    true = lists:member({call_ext_only,3,Apply}, proplists:get_value(tail,Instructions)),
    true = lists:member({call_ext_last,3,Apply,3}, proplists:get_value(tail_frame,Instructions)),
    true = lists:member({call_ext,3,Apply}, proplists:get_value(non_tail,Instructions)),
    io:format("~p~n",[Instructions]),
    Rows = [{Route,sample(M,Route)} || Route <- [park,tail,tail_frame,non_tail]],
    [{park,S},{tail,S},{tail_frame,S},{non_tail,NonTail}] = Rows,
    true = NonTail =:= S+1,
    io:format("~w~n",[Rows]),
    ok = file:write_file(filename:join(Output,"otp.etf"), term_to_binary(Rows), [exclusive]).

sample(M,Route) ->
    Args = case Route of park -> [self()]; _ -> [M,park,[self()]] end,
    {Pid,Ref} = spawn_opt(M,Route,Args,[monitor,{min_heap_size,233}]),
    receive ready -> ok; {'DOWN',Ref,process,Pid,R0} -> error({early,R0}) after 10000 -> error(no_ready) end,
    Size = parked(Pid,2000),
    Pid ! check,
    receive done -> ok; {'DOWN',Ref,process,Pid,R1} -> error({late,R1}) after 10000 -> error(no_done) end,
    receive {'DOWN',Ref,process,Pid,normal} -> Size after 10000 -> error(no_down) end.

parked(_,0) -> error(no_wait);
parked(Pid,N) ->
    case process_info(Pid,[status,stack_size]) of
        [{status,waiting},{stack_size,S}] -> S;
        _ -> receive after 1 -> parked(Pid,N-1) end
    end.
