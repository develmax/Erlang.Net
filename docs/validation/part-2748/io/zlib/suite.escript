#!/usr/bin/env escript
%% SPDX-License-Identifier: Apache-2.0
%%! +S 2:2 +A 2
-mode(compile).

main([Target]) ->
    {api,[],API} = lists:keyfind(api,1,zlib_SUITE:groups()),
    Names = API ++ [intro,only_allow_owner,sub_heap_binaries,otp_9981,checksum,dictionary_usage,large_deflate],
    Captured = [{Name,capture(Name)} || Name <- Names],
    ok = file:write_file(Target,term_to_binary(Captured,[deterministic]),[exclusive]).

capture(Name) ->
    Parent = self(),
    {Pid,Ref} = spawn_monitor(fun() ->
         Parent ! {self(),apply(zlib_SUITE,Name,[[]])}
    end),
    receive
        {Pid,Value} ->
            receive {'DOWN',Ref,process,Pid,normal} -> ok end,
            io:format("OTP ~p ~p~n",[Name,byte_size(term_to_binary(Value))]),
            Value;
        {'DOWN',Ref,process,Pid,Reason} -> error({Name,Reason})
    after 60000 -> error({Name,timeout})
    end.
