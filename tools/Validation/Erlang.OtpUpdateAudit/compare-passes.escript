#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).

main([Report, Generated, Out | Passes]) ->
    {ok,Bytes} = file:read_file(Report),
    Rows = json:decode(Bytes),
    Paths = lists:sort([binary_to_list(P) || {P,#{<<"equal">> := false}} <- maps:to_list(Rows)]),
    true = Paths =/= [],
    lists:foreach(fun(Path) ->
        Name = list_to_atom(filename:basename(Path, ".beam")),
        true = lists:member(Name, [beam_ssa_opt, beam_ssa_type]),
        true = code:unstick_mod(Name),
        {module,Name} = code:load_abs(filename:rootname(Path))
    end, Passes),
    {ok,F} = file:open(Out,[write,exclusive]),
    try
        lists:foreach(fun(P) ->
            Original = filename:join(code:root_dir(),P),
            Candidate = filename:join(Generated,P),
            Result = try compare(Original,Candidate)
                catch C:E -> #{error => iolist_to_binary(io_lib:format("~p ~0P",[C,E,8]))}
            end,
            ok = file:write(F,[json:encode(Result#{path => list_to_binary(P)}),"\n"])
        end,Paths)
    after file:close(F) end.

compare(Original, Candidate) ->
    {ok,{M,[{compile_info,Info},{abstract_code,{raw_abstract_v1,Forms}}]}} =
        beam_lib:chunks(Original,[compile_info,abstract_code]),
    Options = proplists:get_value(options,Info,[]),
    %% Abstract forms already include preprocessing and parse transformations.
    Filtered = [Opt || Opt <- Options, not is_transform(Opt)],
    Source = proplists:get_value(source,Info,atom_to_list(M) ++ ".erl"),
    {ok,M,Binary,_} = compile:noenv_forms(Forms,[binary,return,{source,Source}|Filtered]),
    {ok,M,Native} = beam_lib:all_chunks(Binary),
    {ok,M,New} = beam_lib:all_chunks(Candidate),
    {ok,M,Old} = beam_lib:all_chunks(Original),
    {ok,{M,[{atoms,OriginalAtoms}]}} = beam_lib:chunks(Original,[atoms]),
    {ok,{M,[{atoms,GeneratedAtoms}]}} = beam_lib:chunks(Candidate,[atoms]),
    Hint = case {OriginalAtoms -- GeneratedAtoms, GeneratedAtoms -- OriginalAtoms} of
        {[{Index,inplace}],[{Index,To}]} when To =:= copy; To =:= reuse -> To;
        _ -> null
    end,
    %% OTP beam_asm derives vsn and old_uniq from the image. Check the actual
    %% values before separating them from structural changes in the fun table.
    case proplists:get_value("Attr",New) =:= proplists:get_value("Attr",Old) of
        false ->
            Attrs = attributes(Original,Old),
            Attrs = attributes(Candidate,New);
        true -> ok
    end,
    NewEntries = entries(Candidate,New),
    OldEntries = entries(Original,Old),
    NativeEntries = entries(Binary,Native),
    #{hint => Hint, compiler => list_to_binary(proplists:get_value(version,Info,[])),
      entriesChanged => NewEntries =/= OldEntries,
      target => diff(Native,New,NativeEntries,NewEntries),
      shipped => diff(Native,Old,NativeEntries,OldEntries)}.

attributes(Image,Chunks) ->
    {ok,{_,<<Vsn:128>>}} = beam_lib:md5(Image),
    {value,{vsn,[Vsn]},Rest} = lists:keytake(vsn,1,binary_to_term(proplists:get_value("Attr",Chunks))),
    Rest.

entries(Image,Chunks) ->
    {ok,{_,<<Uniq:27,_:101>>}} = beam_lib:md5(Image),
    <<Count:32,Table/binary>> = proplists:get_value("FunT",Chunks,<<0:32>>),
    true = byte_size(Table) =:= 24 * Count,
    [begin Uniq = Field, Parts end || <<Parts:20/binary,Field:32>> <= Table].

is_transform({parse_transform,_}) -> true;
is_transform(_) -> false.

diff(A,B,EntriesA,EntriesB) ->
    [<<"FunEntries">> || EntriesA =/= EntriesB] ++
    [list_to_binary(K) || K <- lists:usort([Name || {Name,_} <- A++B]),
        proplists:get_value(K,A) =/= proplists:get_value(K,B)].
