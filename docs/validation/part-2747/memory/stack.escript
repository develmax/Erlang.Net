#!/usr/bin/env escript
%%! +S 2:2 +A 1
-mode(compile).

main([Dir]) ->
    {module,stack_case} = code:load_abs(filename:join(Dir,"stack_case")),
    Cases=[dump,{nest,3},{nest,40},sensitive,invalid,false,true,
           {remote,untouched},{remote,true},{remote,false},{trace,true},{trace,false}],
    lists:foreach(fun({N,K}) ->
        {P,M} = spawn_monitor(fun() ->
            V = stack_case:sample(K),
            ok = file:write_file(file(Dir,"otp",N),term_to_binary(V))
        end),
        receive {'DOWN',M,process,P,normal} -> ok; {'DOWN',M,process,P,R} -> exit(R)
        after 30000 -> exit(timeout) end
    end,lists:enumerate(Cases)),
    ok=file:write_file(filename:join(Dir,"cases.etf"),term_to_binary(Cases)),
    erts_debug:set_internal_state(available_internal_state,true),
    Keys=[key,'$process_label'],
    Ids=maps:from_list([{Atom,I} || I<-lists:seq(0,erlang:system_info(atom_count)-1),
        Atom<-[erts_debug:get_internal_state({atom,I})],lists:member(Atom,Keys)]),
    io:format("indices ~B,~B~n",[maps:get(key,Ids),maps:get('$process_label',Ids)]);
main([Dir, "compare"]) ->
    {ok,B}=file:read_file(filename:join(Dir,"cases.etf")),
    lists:foreach(fun({N,K}) ->
        Ref = value(Dir,"otp",N),
        Clr = value(Dir,"clr",N),
        compare(K, Ref, Clr)
    end,lists:enumerate(binary_to_term(B))).

file(Dir,Vm,N) -> filename:join(Dir, Vm ++ "-" ++ integer_to_list(N) ++ ".etf").
value(Dir,Vm,N) ->
    {ok,B}=file:read_file(file(Dir,Vm,N)), binary_to_term(B).

compare({remote,_}=K,{A,B,C,D,E},{F,G,H,I,J}) ->
    row({K,stack},A,F), row({K,snapshot},B,G),
    report({K,default},C,H), report({K,all},D,I), row({K,inside},E,J);
compare(K,A,B) -> row(K,A,B).

report(K,A,B) ->
    row({K,keys},[X || {X,_}<-A],[X || {X,_}<-B]),
    case K of
        {{remote,Mode},all} ->
            G=proplists:get_value(garbage_collection_info,A),
            H=proplists:get_value(garbage_collection_info,B),
            io:format("heap ~w ~w ~w ~w~n",[Mode,proplists:get_value(heap_size,G),
                proplists:get_value(heap_size,H),
                lists:keydelete(heap_size,1,G)=:=lists:keydelete(heap_size,1,H)]);
        _ -> ok
    end,
    lists:foreach(fun({{X,U},{X,V}}) -> row({K,X},U,V) end,lists:zip(A,B)).

row(K,A,B) ->
    X=normalize(A), Y=normalize(B),
    case X =:= Y of
        true -> io:format("match ~0p~n",[K]);
        false -> io:format("mismatch ~0p ~0p ~0p~n",[K,X,Y])
    end.

normalize(<<"Program counter: ",_/binary>>=Raw) ->
    %% A native IP is not a guest offset. Preserve function, arity, order,
    %% frame count, every Y register, Catch tag, term and all line breaks.
    B1=re:replace(Raw,<<"0x[0-9a-f]{16}">>,<<"#addr">>,[global,{return,binary}]),
    B2=re:replace(B1,<<" \\+ [0-9]+\\)">>,<<" + #off)">>,[global,{return,binary}]),
    re:replace(B2,<<"<\\d+\\.\\d+\\.\\d+>">>,<<"#pid">>,[global,{return,binary}]);
normalize(P) when is_pid(P) -> pid;
normalize(T) when is_tuple(T) -> list_to_tuple(normalize(tuple_to_list(T)));
normalize(L) when is_list(L) -> lists:map(fun normalize/1,L);
normalize(V) -> V.
