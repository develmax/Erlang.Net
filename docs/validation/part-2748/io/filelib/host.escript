#!/usr/bin/env escript
%%! +S 2:2 +A 2
-mode(compile).

main([Base,Output,HasLink]) ->
    {win32,nt} = os:type(),
    ok = logger:set_primary_config(level,emergency),
    Root = filename:absname(Base),
    P = fun(Name) -> filename:join(Root,Name) end,
    Patterns = ["*", "a*", "*?", "??", "*.txt", "??.txt", "[kfb]*", "[]a-z]*",
                "[!]*", "[a-f]*", "[kf][ob].txt", "ko.txt", "fb.txt", "absent",
                "nested/*", "nested/inner/*", "*/inner/*.txt", "**", "**/*.txt", "**/deep.*",
                "**/*.erl", "**/inner/*", "**/src/*/*.erl", "*/../ko.txt","*/..","**/..",
                "{ko,fb}.*", "{nested,src}/*/*", "{,k}o.txt","**/{a*,deep*}",
                "[[]literal[]]", "\\[literal\\]", "a@e", "a\\@e","a@@e",
                "*.text", "????.text", ".[a-z]*","a*.missing", "missing/../fb.txt",
                "ko.txt/../fb.txt", "nested/../fb.txt", "a?*?*", "**/**/deep.txt"],
    Backends = [file,prim_file,erl_prim_loader],
    Links = case HasLink of "yes" -> ["alias", "alias/inner"]; "no" -> [] end,
    Names = [Root|[P(Name) || Name <- ["nested", "nested/inner", "ko.txt","absent","ko.txt/nope"] ++ Links]],
    Ebin = P("ebin"),
    Tests =
        [{filelib,wildcard,[Pat,Root,Mod]} || Pat <- Patterns, Mod <- Backends] ++
        [{filelib,wildcard,[Root ++ "/" ++ Pat]} || Pat <- Patterns] ++
        [{filelib,wildcard,[Pat,Root]} || Pat <- Patterns] ++
        [{filelib,F,[Name,Mod]} || Mod <- Backends,
            F <- [is_dir,is_file,is_regular,file_size,last_modified],Name <- Names] ++
        [{Mod,F,[Name]} || Mod <- [file,prim_file],F <- [list_dir,list_dir_all,read_link,read_link_all],
            Name <- Names ++ [unicode:characters_to_binary(Root),[],{},[0]]] ++
        [{erl_prim_loader,F,[Name]} || F <- [list_dir,read_file_info,read_link_info],
            Name <- [[],<<>>,invalid,[1|bad],{badname}]] ++
        [{filelib,fold_files,[Root,Pat,Recurse,collect,[],Mod]} || Mod <- Backends,Recurse <- [false,true],
            Pat <- ["^","^..[.]txt$", "[.]text$", "^ko[.]txt$", "^$", "^(?:ko|fb)\\.[a-z]+$","[.]erl$"]] ++
        [{filelib,fold_files,[Root,"^",false,no_callback,[]]},
         {filelib,fold_files,[Root,"^$",invalid,no_callback,[]]},
         {filelib,find_file,["sample.erl",Ebin]}, {filelib,find_file,["sample.erl",Ebin,[{"ebin","src/*"}]]},
         {filelib,find_source,[P("ebin/sample.beam")]}, {filelib,find_source,["sample.beam",Ebin]},
         {filelib,find_source,["sample.beam",Ebin,[{".beam",".erl",[{"ebin","src/*"}]}]]},
         {filelib,find_source,["parser.erl",Ebin]}, {filelib,find_source,["native.so",P("priv")]},
         {filelib,find_source,["build",Ebin]}, {filelib,find_source,["schema.beam",Ebin]}] ++
        [{filelib,safe_relative_path,[Text,Root]} || Path <- ["", ".", "..", "nested", "nested/../fb.txt",
            "nested/inner/../..", "../fb.txt", "nested/../../ko.txt","absent/../ko.txt"] ++ Links,
            Text <- [Path,list_to_binary(Path)]] ++
        [{filelib,ensure_dir,["changes/a/b/file"]}, {filelib,ensure_dir,["changes/a/b/file"]},
         {filelib,ensure_path,["changes/c/d"]}, {filelib,ensure_path,[<<"changes/c/d/e">>]},
         {file,make_dir,["changes/a"]},{prim_file,make_dir,["changes/f"]},
         {filelib,ensure_path,["changes/plain"]},{filelib,ensure_path,["changes/plain/child"]},
         {filelib,ensure_dir,[<<"changes/plain/data">>]}],
    Rows = [{M,F,A,observe(M,F,A)} || {M,F,A} <- Tests],
    io:format("~p live observations~n",[length(Rows)]),
    ok = file:write_file(Output,term_to_binary(Rows,[deterministic]),[exclusive]).

observe(filelib,fold_files,[D,P,R,collect,Acc,Mod]) ->
    {ok,filelib:fold_files(D,P,R,fun(H,T) -> [H|T] end,Acc,Mod)};
observe(M,F,A) ->
    try apply(M,F,A) of Value -> {ok,Value}
    catch error:_ ->
        {Pid,Ref} = spawn_monitor(M,F,A),
        receive
            {'DOWN',Ref,process,Pid,{Reason,[_|_]=Stack}} -> {error,Reason,Stack};
            {'DOWN',Ref,process,Pid,Other} -> error({unexpected_exit,M,F,A,Other})
        after 5000 -> error({timeout,M,F})
        end
    end.
