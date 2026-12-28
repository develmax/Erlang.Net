#!/usr/bin/env escript
%%! +S 2:2 +A 1
-mode(compile).

main([Dir, File]) ->
    {module,dictionary_case} = code:load_abs(filename:join(Dir,"dictionary_case")),
    Kinds = [small,reverse,collision,lists,tuple,large,binary,mixed],
    Rows = [begin
        Parent = self(),
        {P,M} = spawn_monitor(fun() -> Parent ! {self(),dictionary_case:run(K)} end),
        receive {P,Value} ->
            receive {'DOWN',M,process,P,normal} -> {K,Value} end
        after 10000 -> exit(missing_result) end
    end || K <- Kinds],
    ok = file:write_file(File, term_to_binary(Rows)).
