#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1 -noshell
%% Use a new private working directory. All files are data only.
-mode(compile).
-include_lib("kernel/include/file.hrl").
-define(L,erl_prim_loader).

main([]) ->
    "29"=erlang:system_info(otp_release),
    {ok,V}=file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    "29.2.1"=string:trim(binary_to_list(V)),
    {win32,_}=os:type(),
    {ok,[]}=file:list_dir("."),
    {ok,Base}=file:get_cwd(),
    {ok,Path}=?L:get_path(),
    Exports=lists:sort([MFA||{F,_}=MFA<-?L:module_info(exports),F=/=module_info]),
    State=?L:prim_init(),
    {prim_state,false,undefined}=State,
    Files=files(),
    ok=file:make_dir("modules"),
    [ok=file:write_file(Name,Bytes,[exclusive])||{Name,Bytes}<-Files],
    Root={Base,State,Files},
    try
        ok=?L:set_path([]),
        Groups=[observe_group(Name,Keys,Root)||{Name,Keys}<-groups()],
        Data={Exports,Files,Groups},
        io:format("loader signatures ~p~n",[Exports]),
        io:format("groups ~p~n",[[{Name,length(Rows)}||{Name,Rows}<-Groups]]),
        [io:format("~p ~0p ~0p~n",[Name,Key,Result])||{Name,Rows}<-Groups,{Key,Result}<-Rows],
        ok=file:write_file("loader_contract.etf",term_to_binary(Data,[{minor_version,2}]),[exclusive])
    after
        _=?L:set_primary_archive(undefined,undefined,undefined,undefined),
        ok=?L:purge_archive_cache(),
        ok=?L:set_path(Path)
    end.

files() ->
    A="app/ebin/",
    Names=[{"first",<<"top">>},{A++"plain.beam",<<"archive">>},
           {A++"another.beam",<<"other">>},{"app/priv/data",<<"protected">>},
           {"empty",<<>>},{"a/b/c/d/e",<<"depth">>},{"last",<<"end">>}],
    Zip=archive(Names,[]),
    Deflated=archive([{"deflated/value",binary:copy(<<"compressible ">>,32)}],all),
    Duplicates=archive([{"same",<<"one">>},{"same",<<"two">>}],[]),
    Primary=archive([{"first/ebin/data",<<"one">>},{"second/ebin/file",<<"two">>},
                     {"first/priv/data",<<"private">>},{"ebin/extra",<<"extra">>}],[]),
    Changed=archive([{"first/ebin/data",<<"replacement">>}],[]),
    [{"plain",<<"plain">>},{"modules/plain.beam",<<"disk">>},{"modules/another.beam",<<"local">>},
     {"sample.ez",Zip},{"compressed.ez",Deflated},{"duplicates.ez",Duplicates},
     {"bad.ez",<<"invalid zip">>},{"primary.pkg",Primary},{"replacement.pkg",Changed}].

archive(Names,Mode) ->
    Date={{2025,2,3},{4,5,6}},
    Entry=fun({Name,Data}) ->
        {Name,Data,#file_info{type=regular,size=byte_size(Data),access=read_write,
          mode=8#100644,mtime=Date,ctime=Date,atime=Date,links=1,major_device=0,
          minor_device=0,inode=0,uid=0,gid=0}}
    end,
    {ok,{"fixture.ez",Bytes}}=zip:create("fixture.ez",lists:map(Entry,Names),
                  [memory,{compress,Mode},{extra,[]}]),
    Bytes.

calls(F,Items) -> [{call,F,[Item]}||Item<-Items].
groups() ->
    P="sample.ez",
    E=P++"/app/ebin",
    B=E++"/plain.beam",
    Q="duplicates.ez/same",
    A="primary.pkg",
    M=A++"/first/ebin/data",
    FileLists=[P,P++"/",P++"/app",P++"/app/",E,E++"/",B,
               P++"/a",P++"/a/b/c/d",P++"/first",P++"/missing",
               P++"/a//b",P++"/./app","missing.ez","bad.ez","modules","plain","missing"],
    Sources=["plain","missing","modules/plain.beam",P,P++"/",B,P++"/first",P++"/app/priv/data",
             P++"/app",P++"/app/",P++"/a/b/c/d/e",P++"/empty",P++"/missing",
             "missing.ez/name","bad.ez/name","compressed.ez/deflated/value",
             P++"\\app\\ebin\\plain.beam","./"++B,"sample.EZ/app/ebin/plain.beam"],
    Local=["plain","modules/plain.beam","missing",P,P++"/app",P++"/app/ebin",B,
           P++"/app/priv/data",P++"/last",P++"/empty",P++"/app/",P++"/unknown","missing.ez","bad.ez"],
    Mods=[plain,another,absent],
    [{paths,[{call,get_path,[]},{call,set_path,[[modules,123,<<"skip">>,{"skip"},[],[plain],"."]]},
              {call,get_path,[]},{call,set_path,[bad]},{call,get_path,[]},{call,set_path,[[]]}]
           ++calls(is_basename,["","a",".","..","/","/a","b/","a/b","a\\b","x:","x:rel","1:text",
                      ["dir","file"],[plain],['a/b'],["a",['\\']],[1,2],foo,<<"a">>,[97|bad]])},
     {startup,[state,config,cwd,drive,prim_cwd,prim_drive,
               {call,get_cwd,["x"]},{call,get_cwd,[bad]},{call,read_file,[<<"bad">>]},
               {call,list_dir,[bad]},{call,set_primary_archive,["x",<<>>,bad,none]}]},
     {raw,calls(read_file,Sources)++calls(list_dir,FileLists)
           ++[{info,Op,Name}||Name<-Local,Op<-[read_file_info,read_link_info]]},
     {search,calls(get_file,["plain",plain,"missing",B,{bad}])++
            [{call,set_path,[["missing",modules,E]]},{call,get_path,[]}]
            ++calls(get_file,["plain.beam",'another.beam',"plain","absent.beam","modules/plain.beam",B])
            ++[{call,set_path,[[E,"modules"]]},{call,get_path,[]},{call,get_file,["plain.beam"]},
               {call,set_path,[[]]}]},
     {primitives,[{prim,prim_read_file,Name}||Name<-Sources]
         ++[{prim,prim_list_dir,Name}||Name<-FileLists]
         ++[{prim_info,Name,Follow}||Name<-Local,Follow<-[true,false]]
         ++[cache,archive_tuple,archive_direct]},
     {caching,[purge,{call,read_file,[Q]},{call,read_file,[Q]},purge,{call,read_file,[Q]},
               purge,{call,list_dir,[P]},{call,list_dir,[P]},purge,{call,list_dir,[P]}]},
     {modules,[{batch,Mode,Mods,Paths}||Paths<-[["missing","plain","modules"],[E,"modules"],[]],
                 Mode<-[ok,failure,wrong,throw,exit,exception]]++
              [{call,set_path,[[E]]},{batch,ok,[plain,absent,another],default},
               {call,set_path,[[modules]]},{batch,ok,[plain,absent,another],default},
               {call,set_path,[[]]}]},
     {primary,[reset,{primary,valid},primary_config,{call,list_dir,[A]},{call,list_dir,[A++"/first"]},
               {call,read_file,[M]},{call,read_file,["./"++M]},
               {call,read_file,[A++"/first/../first/ebin/data"]},{call,read_file,["plain"]},
               purge,{call,read_file,[M]},reset,config,{call,read_file,[M]},reset,
               {primary,valid},{primary,stale},{call,read_file,[M]},parser_called,{call,read_file,[M]},
               reset,{primary,broken},config,reset,purge]}].

observe_group(Name,Keys,Root) ->
    %% The client and server caches open separately. A virtual directory
    %% carries the file_info captured before reading the archive.
    case Name of
        N when N=:=raw; N=:=primitives ->
            {ok,Info}=prim_file:read_file_info("sample.ez"),
            put(loader_sample_metadata,Info);
        _->ok
    end,
    {Name,[{Key,observe(Key,Root)}||Key<-Keys]}.

observe(Key,Root) ->
    try probe(Key,Root) of Result->{returned,Result}
    catch
        error:function_clause:Stack ->
            case Stack of
                [{?L,F,Args,_}|_] when is_list(Args) -> {raised,error,function_clause,F,length(Args)};
                _ -> {raised,error,function_clause}
            end;
        Class:Reason -> {raised,Class,Reason}
    end.

probe({call,Name,Args},_) -> apply(?L,Name,Args);
probe(state,_) -> ?L:prim_init();
probe(config,_) -> persistent_term:get(?L);
probe(cwd,{Root,_,_}) -> {ok,Root}=?L:get_cwd(),ok;
probe(drive,{Root,_,_}) -> {ok,Root}=?L:get_cwd(lists:sublist(Root,2)),ok;
probe(prim_cwd,{Root,S,_}) -> {{ok,Root},S}=?L:prim_get_cwd(S,[]),ok;
probe(prim_drive,{Root,S,_}) -> {{ok,Root},S}=?L:prim_get_cwd(S,[lists:sublist(Root,2)]),ok;
probe({info,F,Name},_) -> describe(Name,apply(?L,F,[Name]));
probe({prim,F,Name},{_,S,_}) -> {Result,S}=apply(?L,F,[S,Name]),Result;
probe({prim_info,Name,Follow},{_,S,_}) ->
    {Result,S}=?L:prim_read_file_info(S,Name,Follow),describe(Name,Result);
probe(cache,{Root,_,_}) ->
    {{ok,{primzip,Entries,_,_,_}},#file_info{type=directory}}=get(Root++"/sample.ez"),
    [{Components,erlang:fun_info(Info,name),erlang:fun_info(Bin,name)}
        ||{primzip_file,Components,Info,Bin}<-Entries];
probe(archive_tuple,{Root,_,_}) -> ?L:read_file({archive,Root++"/sample.ez","app/ebin/plain.beam"});
probe(archive_direct,{Root,S,_}) ->
    {Result,S}=?L:prim_list_dir(S,{archive,Root++"/sample.ez","app/ebin"}),Result;
probe(purge,_) -> ?L:purge_archive_cache();
probe({batch,Mode,Mods,Path},_) ->
    Fn=fun(_,File,Bytes)->
        Payload={File,Bytes,self()=:=whereis(?L)},
        case Mode of
            ok->{ok,Payload};
            failure->{error,Payload};
            wrong->{unknown,Payload};
            throw->throw(Payload);
            exit->exit(Payload);
            exception->erlang:error(Payload)
        end
    end,
    {ok,{Success,Failure}}=case Path of
        default -> ?L:get_modules(Mods,Fn);
        _ -> ?L:get_modules(Mods,Fn,Path)
    end,
    %% Independent workers may finish in either order.
    case Path of
        ["sample.ez/app/ebin"|_] -> {Success,Failure};
        default ->
            case ?L:get_path() of
                {ok,["sample.ez/app/ebin"]} -> {Success,Failure};
                _ -> {lists:sort(Success),lists:sort(Failure)}
            end;
        _ -> {lists:sort(Success),lists:sort(Failure)}
    end;
probe(reset,_) -> ?L:set_primary_archive(undefined,undefined,undefined,undefined);
probe(primary_config,{Root,_,_}) ->
    {efile,Path}=persistent_term:get(?L),
    true=Path=:=Root++"/primary.pkg",ok;
probe({primary,Mode},{Root,_,Files}) ->
    Name="primary.pkg",
    {ok,Initial}=prim_file:read_file_info(Name),
    Bytes=case Mode of broken-><<"bad">>;_->proplists:get_value(Name,Files) end,
    Info=case Mode of stale->Initial#file_info{mtime=undefined};_->Initial end,
    Receiver=self(),
    Changed=proplists:get_value("replacement.pkg",Files),
    Parser=fun(Path)-> Receiver!{refreshed,Path,self()=:=whereis(?L)},{ok,Changed} end,
    case ?L:set_primary_archive(Name,Bytes,Info,Parser) of
        {ok,[Absolute|Directories]} -> true=Absolute=:=Root++"/"++Name,{ok,Directories};
        Error -> Error
    end;
probe(parser_called,{Root,_,_}) ->
    receive {refreshed,Absolute,Server} -> {Absolute=:=Root++"/primary.pkg",Server}
    after 0 -> missing end.

describe(Name,{ok,#file_info{type=directory}=Info}) ->
    [Container|_]=string:split(Name,"/"),
    Parent=case Container of
        Name -> {ok,Current}=prim_file:read_file_info(Name),Current;
        "sample.ez" -> get(loader_sample_metadata)
    end,
    Info=Parent#file_info{type=directory},
    {ok,directory,Info#file_info.size};
describe(Name,{ok,Info}) when Name=:="plain";Name=:="modules/plain.beam" ->
    {ok,Info}=prim_file:read_file_info(Name),
    {ok,regular,Info#file_info.size};
describe(_,Other)->Other.
