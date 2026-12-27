#!/usr/bin/env escript
%%! +S 2:2 +A 2
-mode(compile).

main([Output]) ->
    {ok, Version} = file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(Version),
    {win32, nt} = os:type(),
    ok = logger:set_primary_config(level, emergency),
    Exports = lists:sort([{F,A} || {F,A} <- filelib:module_info(exports), F =/= module_info]),
    Missing = "erlang_net_missing_469106c4b7f4498f9ea383a619709f9c",
    {error, enoent} = file:read_file_info(Missing),
    Cases = [{portable, rows(filelib, portable(Missing))}, {windows, rows(filelib, windows(Missing))},
             {regex,rows(re, regex())}, {matches,matches()}],
    All = lists:append([Rows || {_,Rows} <- Cases]),
    Exports = lists:usort([{F,length(A)} || {M,Rows} <- Cases, M =:= portable orelse M =:= windows, {F,A,_} <- Rows]),
    Bad = length([Reason || {_,_,{error,Reason,_}} <- All]),
    io:format("~p signatures, ~p results, ~p exceptions~n", [length(Exports),length(All)-Bad,Bad]),
    io:format("~p~n", [[{M,length(R)} || {M,R} <- Cases]]),
    ok = file:write_file(Output,term_to_binary({Exports,Cases},[deterministic]),[exclusive]).

rows(M,Calls) -> [{F,A,observe(M,F,A)} || {F,A} <- Calls].

observe(M,F,Args) ->
    try apply(M,F,Args) of Value -> {ok,Value}
    catch error:_ ->
        {Pid,Ref} = spawn_monitor(M,F,Args),
        receive
            {'DOWN',Ref,process,Pid,{Reason,[_|_]=Stack}} -> {error,Reason,Stack};
            {'DOWN',Ref,process,Pid,Other} -> error({unexpected_exit,M,F,Args,Other})
        after 5000 -> error({timeout,M,F})
        end
    end.

portable(M) ->
    [{compile_wildcard,[P]} || P <- ["", "?", "*", "**", "***", "****", "a**", "**x", "a?b", "a/*/..",
        ".", "..", "a/./b", "ab", "[]", "[", "[a", "[]]", "[abc]", "[a-c]", "[a-ba-d]", "[z-a]",
        "[a-b-]", "[-ab]", "[a\\*]", "{}", "{", "{a", "{a,", "{a,b", "{a,b}", "{,x}", "foo{ab,*}?.bin",
        "{a,b}{c,d}", "{a,{b,c}}", "{{a,b},c}", "{a,b}/**/[a-z]*", "a,b}", "\\{", "\\*\\?", "\\", "\\\\",
        "\\@e", "@@","@e*", "a\\[", "[a-\\z]", ["deep","/*.txt"], [atom], [16#1f408,$?],
        [42|bad], [92,42|bad], [64|bad], invalid, <<>>, {}, 42]] ++
    [{wildcard,A} || A <- [[[]],[<<"*">>],["{"],["{", "."],["{",file],["{",".",file],["*",{}],
        ["*",[],[]],[M],[M,file],[M,erl_prim_loader],["*",M],["*",M,file],["**",M,erl_prim_loader],
        ["*",M,missing_backend]]] ++
    [{F,A} || F <- [is_dir,is_file,is_regular,last_modified,file_size],
              A <- [[M],[M,file],[M,prim_file],[M,erl_prim_loader],[M,missing_backend],[M,42],[{}],
                    [<<>>,erl_prim_loader],[bad,erl_prim_loader]]] ++
    [{F,[Path]} || F <- [ensure_dir,ensure_path], Path <- ["/",42]] ++
    [{fold_files,A} || A <- [[M,"^",true,none,[]],[M,"[",false,none,[]],[M,atom,false,none,[]],
        [M,"^",true,none,[],file],[M,".",true,none,[],missing_backend],[M,"^",false,none,[],42]]] ++
    [{find_source,A} || A <- [[M ++ "/none.beam"],["none.beam",M],["none",M,bad],
        ["none.beam",M,[{".beam",".erl",[]}] ],["none",M,[{"",".src",[bad]}]],["x",M,[{},{"a","b"}]]]] ++
    [{find_file,A} || A <- [["x",M],["x",M,bad],["x",M,[{bad,"b"}]],["x",M,[{},{"a","b"}]],
        ["x",M,[{"",""}]],["x",M,[{"",""}|bad]]]] ++
    [{safe_relative_path,[P,M]} || P <- ["",".","..","./a","a/..","a/./b/../c","a/../../c","../a","/a",
        "a//b", "x/../y/../z", ["a", ["/b"]], test, <<>>, <<".">>, <<"..">>, <<"a/..">>, <<"a/b/../c">>]].

windows(M) ->
    [{compile_wildcard,[P]} || P <- ["c:","C:*.txt","D:/a/*","//server/share/a/*","a\\b/*","/root/**/*.erl",
        [42,{}],[-1], [0,42], [42,0], [16#110000]]] ++
    [{wildcard,[P,missing_backend]} || P <- ["f","f/..","**","*","a/?", M]] ++
    [{safe_relative_path,[P,M]} || P <- ["C:/foo","C:foo","//server/share/a","foo\\..\\bar",42,{},<<"D:/">>]].

regex() ->
    [{compile,[P,[unicode]]} || P <- ["[", "a(", "a)", "a**", "*", "[z-a]", "a{4,1}",
        [16#1f408,$(], [92], <<255>>, invalid]] ++
    [{compile,["a",Opts]} || Opts <- [[not_an_option],[global],[{capture,none}],invalid]] ++
    [{run,["anything","a",Opts]} || Opts <- [[not_an_option],invalid]] ++
    [{compile,[Bad,[]]} || Bad <- [invalid,[16#411],{no},[1|bad]]] ++
    [{run,[Subject,P,[{capture,none}]]} || {Subject,P} <- [
        {"a","("},{invalid,"x"},{"abc",invalid},{"123","^[0-9]+$"},{<<"test">>,"^t[ae]st$"},
        {<<255>>,<<"^.$">>},{[16#411],"x"},{["test",<<0,"file">>],"file$"},{<<"ab">>,"^a$"}]].

matches() ->
    [{probe,[P,S],{ok,probe(P,S)}} ||
        P <- ["^","^..[.]","[.]text$","^ko[.]txt$","^$","^.$","^[^x]$","^(a|b).*$","^\\w+\\d$",
              "^(?:foo|bar){1,2}$","^\\s+$","^\\.$",[16#1f408,$+],"^[^]]$","^[^-]$","^[a-z]*$"],
        S <- ["","a","a1","ko.txt","xd.text","foo","barfoo"," ",".",[16#1f408],[16#410,$8]]].

probe(P,S) ->
    {ok,{re_pattern,N,U,C,_}=Compiled} = re:compile(P,[unicode]),
    {N,U,C,re:run(S,Compiled,[{capture,none}])}.
