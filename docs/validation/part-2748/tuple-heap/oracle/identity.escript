#!/usr/bin/env escript
-mode(compile).
main([Dir]) ->
    {ok,Version} = file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(Version),
    {module,tuple_alias} = code:load_abs(filename:join(Dir,"tuple_alias")),
    Cases = [{Mode,N} || Mode <- [direct,dynamic,list], N <- [4,16,64,127,233,256,512]],
    lists:foreach(fun({Mode,N}) ->
        {P,M} = spawn_monitor(tuple_alias,run,[self(),N,Mode]),
        receive {ok,N} -> ok; {'DOWN',M,process,P,R} -> error({Mode,N,R}) after 12000 -> error(timeout) end,
        receive {'DOWN',M,process,P,normal} -> ok after 12000 -> error(timeout) end
    end,Cases),
    io:format("~B cases pass~n",[length(Cases)]).
