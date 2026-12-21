#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).

main([Report,Generated,Output | Extras]) ->
    {ok,Bytes} = file:read_file(Report),
    Rows = json:decode(Bytes),
    Paths = [binary_to_list(P) || {P,#{<<"changedChunks">> := Chunks}} <- maps:to_list(Rows),
                 lists:member(<<"Docs">>,Chunks)],
    true = Paths =/= [],
    case Extras of
        [] -> ok;
        [Old] ->
            true = code:unstick_mod(beam_doc),
            {module,beam_doc} = code:load_abs(filename:rootname(Old))
    end,
    {ok,F} = file:open(filename:absname(Output),[write,exclusive]),
    Root = code:root_dir(),
    Target = filename:absname(Generated),
    try
        lists:foreach(fun(P) ->
            File = filename:join(Root,P),
            Name = filename:basename(P,".beam") ++ ".erl",
            App = filename:dirname(filename:dirname(File)),
            [Source] = filelib:wildcard(filename:join([App,"src","**",Name])),
            {ok,{M,[{compile_info,I}]}} = beam_lib:chunks(File,[compile_info]),
            {ok,Original} = file:read_file(File),
            {ok,Candidate} = file:read_file(filename:join(Target,P)),
            ok = file:set_cwd(filename:dirname(Source)),
            Includes = [{i,filename:join(App,"include")},{i,filename:join(code:lib_dir(kernel),"include")},
                        {i,filename:join(code:lib_dir(stdlib),"include")}],
            Options = [O || O <- proplists:get_value(options,I), not is_include(O)],
            {ok,M,Image,_} = compile:noenv_file(Name,[binary,return|Includes ++ Options]),
            Doc = docs(Image),
            Row = #{path => list_to_binary(P),target => Doc =:= docs(Candidate),shipped => Doc =:= docs(Original)},
            ok = file:write(F,[json:encode(Row),"\n"])
        end,lists:sort(Paths))
    after file:close(F) end.

is_include({i,_}) -> true;
is_include(_) -> false.

docs(Beam) ->
    {ok,_,Chunks} = beam_lib:all_chunks(Beam),
    {_,Doc} = lists:keyfind("Docs",1,Chunks),
    {docs_v1,Anno,Language,Format,Text,Meta,Items} = binary_to_term(Doc),
    {Anno,Language,Format,Text,maps:remove(source_path,Meta),Items}.
