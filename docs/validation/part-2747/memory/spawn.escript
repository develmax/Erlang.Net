#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).
main([D]) ->
    {module,spawn_cost}=code:load_abs(filename:join(D,"spawn_cost")),
    Cases=[zero,lit,one,two,tail,three,four,tuple,shared,list,same,distinct,tags],
    Rows=[{K,spawn_cost:run(K)}||K<-Cases],
    lists:foreach(fun(R)->io:format("~0p~n",[R]) end,Rows),
    file:write_file(filename:join(D,"spawn_cost.etf"),term_to_binary(Rows)),
    erts_debug:set_internal_state(available_internal_state,true),
    Keys=[key,'$process_label'],
    Ids=maps:from_list([{Atom,I} || I<-lists:seq(0,erlang:system_info(atom_count)-1),
        Atom<-[erts_debug:get_internal_state({atom,I})],lists:member(Atom,Keys)]),
    io:format("indices ~B,~B~n",[maps:get(key,Ids),maps:get('$process_label',Ids)]);
main([D,Reference]) ->
    Read=fun(F) -> {ok,B}=file:read_file(F),binary_to_term(B) end,
    Current=Read(filename:join(D,"spawn_cost.etf")),
    Saved=Read(Reference),
    Fixed=lists:keydelete(tags,1,Saved),
    Fixed=lists:keydelete(tags,1,Current),
    Layouts=[proplists:get_value(K,Fixed)||K<-[same,distinct]],
    true=lists:all(fun(L) -> lists:member(proplists:get_value(tags,L),Layouts) end,[Current,Saved]).
