#!/usr/bin/env escript
%%! +S 2:2 +A 1
-mode(compile).

main([Dir, File]) ->
    {module,info_identity} = code:load_abs(filename:join(Dir,"info_identity")),
    Kinds = [local,remote],
    Rows = [begin
        Parent = self(),
        {P,M} = spawn_monitor(fun() -> Parent ! {self(),info_identity:run(K)} end),
        receive {P,Value} ->
            receive {'DOWN',M,process,P,normal} -> {K,Value} end
        after 10000 -> exit(missing_result) end
    end || K <- Kinds],
    io:format("~0p~n",[Rows]), ok = file:write_file(File, term_to_binary(Rows)).
