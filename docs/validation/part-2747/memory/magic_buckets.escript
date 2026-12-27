#!/usr/bin/env escript
%%! +S 2:2 +A 1
-mode(compile).

main([Dir, File]) ->
    {module,magic_case} = code:load_abs(filename:join(Dir,"magic_case")),
    Kinds = [invalid,atomics,counter,concurrent,single,multi,large,all,remote],
    Rows = [begin
        Parent = self(),
        {P,M} = spawn_monitor(fun() -> Parent ! {self(),magic_case:run(K)} end),
        receive {P,Value} ->
            receive {'DOWN',M,process,P,normal} -> {K,Value} end
        ; {'DOWN',M,process,P,{Reason,Frames}} when is_list(Frames) -> {K, {error,Reason}} after 10000 -> exit(missing_result) end
    end || K <- Kinds],
    ok = file:write_file(File, term_to_binary(Rows)),
    Stable = [R || {K,_}=R <- Rows, K =/= all],
    ok = file:write_file(File ++ ".fixed", term_to_binary(Stable)),
    Keys=[list_to_atom([I]) || I <- lists:seq(97,102)],
    erts_debug:set_internal_state(available_internal_state,true),
    try
        Indices=[{Atom,I,I band 7} || I<-lists:seq(0,erlang:system_info(atom_count)-1),
              Atom<-[erts_debug:get_internal_state({atom,I})],lists:member(Atom,Keys)],
        io:format("indices ~s~n", [lists:join(",", [integer_to_list(element(2,lists:keyfind(K,1,Indices)))
                                                   || K <- Keys])])
    after erts_debug:set_internal_state(available_internal_state,false) end.
