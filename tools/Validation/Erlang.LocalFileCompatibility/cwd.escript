#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1 -noshell
%% A new private working directory is required for this Windows OTP comparison.
-mode(compile).
-include_lib("kernel/include/file.hrl").

main([]) ->
    "29" = erlang:system_info(otp_release),
    {ok,V}=file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    "29.2.1"=string:trim(binary_to_list(V)),
    {ok,Initial}=file:get_cwd(),
    ok=file:make_dir("work"),
    ok=file:set_cwd("work"),
    {ok,Root}=file:get_cwd(),
    Unicode=[16#e9,16#2603],
    try
        ok=file:make_dir("a"),
        ok=file:make_dir("b"),
        ok=file:make_dir(Unicode),
        ok=file:write_file("a/file",<<"first">>),
        ok=file:write_file("b/file",<<"second">>),
        ok=file:write_file(filename:join(Unicode,"file"),<<"unicode">>),
        Commands=[{set,root},cwd,drive,{set,"."},{set,""},{set,"missing"},cwd,
            {set,"a/file"},{set,"a/file/bad"},{set,"missing/sub"},cwd,
            {set,123},{set,[0]},{set,[65,0,66]},{set,[16#d800]},{set,[16#1f331]},{set,<<0>>},{set,<<255>>},cwd,
            {set,a},cwd,drive,current,prim_drive,files,full,links,info,prim,raw,cooked,read,drive_read,
            {set,"../b"},cwd,drive,current,prim_drive,files,full,links,info,prim,raw,cooked,read,drive_read,
            held,create,rename,copy,clean,remove_current,{set,".."},cwd,
            {set,["a",["/.."],"/b"]},cwd,{set,<<"../a">>},cwd,{set,"..\\b"},cwd,
            {set,root},{set,Unicode},cwd,drive,read,{set,".././a/"},cwd,
            {set,"missing"},cwd,read,{set,root},cwd,
            {prim_set,"a"},cwd,drive,read,
            {prim_set,"../b"},cwd,current,read,
            {prim_set,"../a/file"},cwd,{prim_set,123},{prim_set,<<"..">>},cwd,
            {set,root},cwd],
        Data=[{Key,probe(Key,Root)}||Key<-Commands],
        io:format("~p cwd comparisons~n",[length(Data)]),
        io:format("~0p~n",[Data]),
        ok=file:set_cwd(Initial),
        ok=file:write_file("cwd_contract.etf",term_to_binary(Data,[{minor_version,2}]),[exclusive])
    after
        ok=file:set_cwd(Initial)
    end.

probe({set,root},Root) -> file:set_cwd(Root);
probe({set,Name},_) -> file:set_cwd(Name);
probe({prim_set,Name},_) -> prim_file:set_cwd(Name);
probe(cwd,Root) -> local(file:get_cwd(),Root);
probe(drive,Root) -> local(file:get_cwd(lists:sublist(Root,2)),Root);
probe(current,Root) -> local(prim_file:get_cwd(),Root);
probe(prim_drive,Root) -> local(prim_file:get_cwd(lists:sublist(Root,2)),Root);
probe(drive_read,Root) -> file:read_file(lists:sublist(Root,2)++"file");
probe(files,_) -> {ok,Names}=file:list_dir("."),lists:sort(Names);
probe(full,Root) -> local({ok,filename:absname("file")},Root);
probe(links,_) -> file:read_link("file");
probe(info,_) ->
    {ok,#file_info{size=N,type=regular}}=file:read_file_info("file"),
    {ok,#file_info{size=N,type=regular}}=file:read_link_info("file",[raw]),
    N;
probe(prim,_) -> prim_file:read_file("file");
probe(raw,_) -> open(raw,[read,binary,raw]);
probe(cooked,_) -> open(cooked,[read,binary]);
probe(read,_) -> file:read_file("file");
probe(held,_) ->
    [begin
        Fd=erase(K),
        Data=file:read(Fd,30),
        {K,Data,file:close(Fd)}
    end||K<-[raw,cooked]];
probe(create,_) ->
    ok=file:make_dir("sub"),
    ok=file:write_file("sub/new",<<"created">>),
    {file:read_file("../b/sub/new"),file:read_file("../a/sub/new")};
probe(rename,_) ->
    ok=file:rename("sub/new","sub/renamed"),
    file:read_file("sub/renamed");
probe(copy,_) ->
    OK=file:copy("sub/renamed","sub/copy"),
    {OK,file:read_file("sub/copy")};
probe(remove_current,_) ->
    {ok,Current}=file:get_cwd(),
    {file:del_dir(Current),file:del_dir(".")};
probe(clean,_) ->
    {file:delete("sub/copy"),file:delete("sub/renamed"),file:del_dir("sub")}.

open(Key,Modes) ->
    {ok,Fd}=file:open("file",Modes),
    Result=file:read(Fd,1),
    case get(Key) of undefined->put(Key,Fd);_->ok=file:close(Fd) end,
    Result.

local({ok,Root},Root) -> {ok,"."};
local({ok,Path},Root) ->
    true=lists:prefix(Root++"/",Path),
    {ok,lists:nthtail(length(Root)+1,Path)};
local(Error,_) -> Error.
