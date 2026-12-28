#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1 -noshell
%% OTP-29.2.1 lib/stdlib/src/zip.erl. Run in a fresh writable directory.
-mode(compile).
-include_lib("kernel/include/file.hrl").

main([]) ->
    "29" = erlang:system_info(otp_release),
    {ok,V}=file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    "29.2.1" = string:trim(binary_to_list(V)),
    [] = filelib:wildcard("*.zip"),
    Exports=lists:sort(zip:module_info(exports)--[{module_info,0},{module_info,1}]),
    Files=files(),
    {ok,{_,Sample}}=zip:create("main.zip",Files,[memory,{comment,[65,16#1f331]},{extra,[uid_gid]}]),
    {ok,{_,Single}}=zip:create("one.zip",[hd(Files)],[memory,{extra,[]}]),
    Groups=[
        {direct,direct()},
        {create,creation(Files)},
        {list,listing()},
        {extract,extraction()},
        {headers,headers(Single)},
        {filter,[all,none,regular,nonempty,not_boolean,throw,exit,error,reverse,stopped]},
        {fold,[plain,tuple,nested,stop,throw,exit,error,corrupt]},
        {server,[memory,cooked,skip_directories,invalid,malformed,owner,original]},
        {callbacks,callback_cases()},
        {disk,[raw,cooked]},
        {device,[silent,t,tt,server_t,server_tt,extract,create,error,down]}
    ],
    Results=[{Group,[{Key,observe(fun()->probe(Group,Key,Sample,Files) end)}||Key<-Cases]}||{Group,Cases}<-Groups],
    lists:foreach(fun({Name,Rows})->io:format("~p ~p~n",[Name,length(Rows)]) end,Results),
    io:format("~p observations~n",[lists:sum([length(Rows)||{_,Rows}<-Results])]),
    [] = filelib:wildcard("*.zip"),
    Data=term_to_binary({Exports,Sample,Files,Results},[{minor_version,2}]),
    ok=file:write_file("zip_contract.etf",Data).

files() ->
    [entry("a",<<"abc">>,regular),
     entry("empty",<<>>,regular),
     entry("dir/",<<>>,directory),
     entry("dir/"++[16#e9]++".txt",binary:copy(<<"compress me ">>,13),regular),
     entry("test.zip",<<"this is an uncompressed zip entry">>,regular),
     entry([16#1f331,$.,$x],<<0,1,2,3,4,5,6,7,8,9>>,regular)].

entry(Name,Bytes,Kind) ->
    Time={{2024,5,3},{9,8,6}},
    Info=#file_info{size=byte_size(Bytes),type=Kind,access=read_write,
        atime=Time,mtime=Time,ctime=Time,mode=8#755,links=1,
        major_device=0,minor_device=0,inode=0,uid=1001,gid=2002},
    {Name,Bytes,Info}.

%% Compare complete return terms. For caught failures only the leading frame
%% belongs to the operation itself. The calling escript has a fresh name.
observe(F) ->
    try F() of
        {error,{'EXIT',{Reason,[Frame|_]}}} -> {caught,reason(Reason),Frame};
        Other -> {returned,Other}
    catch Class:Reason -> {raised,Class,Reason}
    end.

reason({badrecord,R}) -> {badrecord,list_to_tuple([fun_shape(X)||X<-tuple_to_list(R)])};
reason(X) -> X.

fun_shape(F) when is_function(F) ->
    {env,Env}=erlang:fun_info(F,env),
    [erlang:fun_info(F,K)||K<-[module,name,arity,index]]++[{captured,length(Env)}];
fun_shape(X) -> X.

direct() ->
    [{F,[X]} || F<-[list_dir,table,unzip,extract,t,tt],X<-[42,#{},bad,<<>>,<<1,2>>,<<0:256>>]]++
    [{F,[bad]}||F<-[zip_get,zip_close,zip_list_dir]]++
    [{F,["name",bad]}||F<-[zip_get,zip_get_crc32]]++
    [{zip_open,[bad]},{zip,["output.zip",[bad]]},{create,["output.zip",[bad]]},
     {foldl,[bad,0,<<"bad">>]},{zip,["m",bad,[memory]]},{create,["m",[bad],[memory]]},
     {zip,["m",[{"name",bad}],[memory]]},
     {list_dir,["missing-archive.zip"]},{unzip,["missing-archive.zip",[memory]]},
     {table,[sample,[bad]]},{unzip,[sample,[bad]]},{extract,[sample,[{extra,[bad]}]]},
     {zip,["m",[],[memory,bad]]},{create,["m",[],[memory,{compress,foo}]]},
     {zip,["m",[],[memory,{uncompress,bar}]]},{zip,["m",[],[memory,{extra,[other]}]]},
     {zip,["m",[],[memory,{compress,{add,[]}}]]},
     {zip,["m",[],[memory,{comment,[16#d800]}]]},
     {list_dir,[sample,[names_only,skip_directories]]},
     {unzip,[sample,[{extra,[]},memory]]},{table,[sample,[{extra,[]},skip_directories]]}].

creation(Files) ->
    [ {F,["test.zip",case K of empty->[]; one->[hd(Files)]; all->Files end,[memory|O]++[{extra,[]}]]}
        || F<-[create,zip], K<-[empty,one,all],
           O<-[[],[cooked],[{comment,"comment"}],[{comment,[16#e9,16#1f331]}],
              [{compress,[]}],[{uncompress,all}],[{uncompress,{del,[".zip"]}}],
              [{compress,[".txt"]},{compress,{add,[".x"]}},{compress,{del,[".txt"]}}],
              [{compress,all},{uncompress,{add,[".txt"]}}]] ]++
    [{create,["m",[{Name,Info,Data}||{Name,Data,Info}<-Files],[memory,{extra,[uid_gid]}]]},
     {zip,["m",[],[memory]]},{create,["m",[],[memory,{extra,[extended_timestamp,uid_gid]}]]}]++
    [{create,["m",[entry("boundary.bin",binary:copy(<<"01234567">>,N),regular)],[memory,{extra,[]}]]}
        || N<-[1023,1024,1025,2049]].

listing() ->
    [{F,[sample]}||F<-[list_dir,table]]++
    [{F,[sample,O]}||F<-[list_dir,table],O<-[[],[cooked],[names_only],[skip_directories],
        [{extra,[]}],[{extra,[uid_gid]}],[{extra,[extended_timestamp,uid_gid]}],
        [skip_directories,{extra,[uid_gid]}],[names_only,{extra,[]}]]].

extraction() ->
    [{F,[sample,[memory|O]]}||F<-[unzip,extract],
       O<-[[],[cooked],[skip_directories],[{file_list,[]}],[{file_list,["a"]}],
          [{file_list,["dir/","empty"]}],[skip_directories,{file_list,["dir/","empty"]}],
          [{file_list,["missing"]}],[{cwd,"root"}],[{extra,[uid_gid]}],[{extra,[]}]]].

patch(B,P,Bytes) ->
    N=byte_size(Bytes), <<Head:P/binary,_:N/binary,Tail/binary>>=B,
    <<Head/binary,Bytes/binary,Tail/binary>>.

headers(B) ->
    C=34,E=C+47,
    <<Prefix:E/binary,End/binary>>=B,
    Desc=patch(patch(patch(B,6,<<8,0>>),14,<<0:96>>),C+8,<<8,0>>),
    Zip64= <<Prefix/binary,16#06064b50:32/little,44:64/little,61,3,45,0,0:64,
        1:64/little,1:64/little,47:64/little,C:64/little,
        16#07064b50:32/little,0:32,E:64/little,1:32/little,
        (patch(End,8,<<16#ffffffff:32>>))/binary>>,
    [{valid,B},{empty,<<0:192>>},{descriptor,Desc},{zip64,Zip64},
     {zip64_bad,patch(Zip64,E,<<"bad!">>)},{zip64_offset,patch(Zip64,E+64,<<0:64>>)},
     {trailing,<<B/binary,0>>},{disk,patch(B,E+4,<<1,0>>)},
     {central,patch(B,C,<<"bad!">>)},{offset,patch(B,E+16,<<1,0,0,0>>)},
     {length,patch(B,C+28,<<255,255>>)},
     {utf8,patch(patch(B,C+8,<<0,8>>),C+46,<<255>>)},
     {latin1,patch(B,C+46,<<255>>)},
     {comment,<<(patch(B,E+20,<<3,0>>))/binary,255,254,253>>},
     {crc,patch(B,14,<<0:32>>)}, {method,patch(B,8,<<12,0>>)},
     {local_utf8,patch(patch(B,6,<<0,8>>),30,<<255>>)},
     {local,patch(B,0,<<"nope">>)},{eof,patch(B,C+42,<<255,255,0,0>>)},
     {seconds,patch(B,C+12,<<31,0>>)}].

callback_cases() ->
    S={1,<<0,1,2,3>>},
    [{{read,N},S}||N<-[0,1,2,3,4,5,1 bsl 64]]++
    [{{pread,P,N},S}||P<-[-1,0,1,2,4,5],N<-[0,2,8]]++
    [{{How,Loc,Pos},S}||How<-[seek,position],Loc<-[bof,cur,eof],Pos<-[-5,0,7]]++
    [{{pwrite,P,[<<7>>,8,[9]]},S}||P<-[0,1,2,3,4]]++
    [{{write,[<<1>>,2,[3]]},S},{{close,"new"},S},{close,S},{{list_dir,x},S},
     {{ensure_path,"dir/"},S},{{set_file_info,"f",x},S},{flush,S},
     {{read,3},{4,<<1,2>>}},{{open,{"f",<<1,2>>},[]},[]},{bad,S}].

probe(G,{F,Args},B,_) when G=:=direct;G=:=create;G=:=list;G=:=extract ->
    apply(zip,F,[case Arg of sample->B;_->Arg end||Arg<-Args]);
probe(headers,{_,Bytes},_,_) -> {observe(fun()->zip:list_dir(Bytes) end), observe(fun()->zip:unzip(Bytes,[memory]) end)};
probe(filter,Key,B,_) -> filter(Key,B);
probe(fold,Key,B,_) -> fold(Key,B);
probe(server,Key,B,_) -> server(Key,B);
probe(callbacks,{Command,State},B,_) ->
    {ok,H}=zip:zip_open(B,[memory]),
    H!{self(),get_state},
    receive {H,Open}->Input=element(5,Open) end,
    ok=zip:zip_close(H),
    Input(Command,State);
probe(disk,Mode,B,_) -> disk(Mode,B);
probe(device,Mode,B,Files) -> device(Mode,B,Files).

filter(Key,B) ->
    put(visited,[]),
    F=fun({zip_file,Name,{file_info,Size,Kind,_,_,_,_,_,_,_,_,_,_,_},_,_,_}) ->
        put(visited,[Name|get(visited)]),
        case Key of
            all->true;
            none->false;
            regular->Kind=:=regular;
            nonempty->Size>0;
            not_boolean->other;
            throw->throw(thrown);
            exit->exit(stopped);
            error->error(badarg);
            _->true
        end
    end,
    Filter={file_filter,F},
    Opts=case Key of
        reverse->[Filter,{file_list,["a"]}];
        stopped->[{file_list,[]},Filter];
        _->[Filter]
    end,
    Value=observe(fun()->zip:unzip(B,[memory|Opts]) end),
    {case Value of {caught,Reason,_} when Key=:=error->{caught,Reason};_->Value end,erase(visited)}.

fold(Key,B) ->
    Fun=fun(Name,Info,Data,Acc)->
        case Key of
            stop->throw(complete);
            throw->throw({stopped,Name});
            exit->exit(failed);
            error->error(badarg);
            _->[{Name,fun_shape(Info),Info(),fun_shape(Data),Data(),Data()}|Acc]
        end
    end,
    Source=case Key of tuple->{"sample.zip",B};nested->{outer,{inner,B}};corrupt-> <<0:256>>;_->B end,
    zip:foldl(Fun,[],Source).

server(original,B)->
    {ok,H}=zip:zip_open(B),
    {zip:zip_list_dir(H),zip:zip_close(H)};
server(invalid,B)->zip:zip_open(B,[bad]);
server(malformed,_)->zip:zip_open(<<0:256>>,[memory]);
server(owner,B)->
    {ok,H}=zip:zip_open(B,[memory]),
    Self=self(),
    spawn(fun()->Self!{self(),zip:zip_get("a",H)} end),
    receive {_,Reply}-> {Reply,zip:zip_close(H)} end;
server(Mode,B)->
    O=case Mode of memory->[memory];_->[memory,Mode] end,
    {ok,H}=zip:zip_open(B,O),
    H!{self(),get_state},
    receive {H,Open}->ok end,
    {openzip,C,Entries,{Position,B},Input,Output,Z,Cwd,Skip,Extras}=Open,
    Ref=monitor(process,H),
    Result={{C,Entries,Position,fun_shape(Input),fun_shape(Output),is_reference(Z),Cwd,Skip,Extras},
        zip:zip_list_dir(H),zip:zip_get(H),zip:zip_get("a",H),zip:zip_get("dir/",H),
        zip:zip_get("missing",H),zip:zip_get("dir/e"++[16#301]++".txt",H),
        zip:zip_get_crc32("a",H),zip:zip_close(H)},
    receive {'DOWN',Ref,process,H,Why}->{Result,Why} end.

disk(Mode,B) ->
    File="input.zip",
    ok=file:write_file(File,B,[exclusive]),
    Opts=case Mode of raw->[];cooked->[cooked] end,
    try
        {ok,H}=zip:zip_open(File,[memory|Opts]),
        Result={zip:list_dir(File,Opts),zip:unzip(File,[memory|Opts]),zip:zip_get(H),zip:zip_close(H)},
        Result
    after ok=file:delete(File)
    end.

device(Mode,B,Files) ->
    Old=group_leader(), Caller=self(),
    Leader=spawn(fun()->leader(Caller,Mode,[]) end),
    true=group_leader(Leader,self()),
    Result=observe(fun()->
        case Mode of
            silent->zip:unzip(B,[memory]);
            t->zip:t(B);
            tt->zip:tt(B);
            extract->zip:unzip(B,[verbose,memory]);
            create->zip:create("archive.zip",Files,[verbose,memory,{extra,[]}]);
            server_t->{ok,H}=zip:zip_open(B,[memory]),ok=zip:t(H),zip:zip_close(H);
            server_tt->{ok,H}=zip:zip_open(B,[memory]),ok=zip:tt(H),zip:zip_close(H);
            _->zip:t(B)
        end
    end),
    true=group_leader(Old,self()),
    Leader!finish,
    receive {Leader,Requests}->{Result,Requests} end.

leader(Caller,Mode,Acc)->
    receive
        {io_request,From,Ref,Request} ->
            case Mode of
                down->Caller!{self(),lists:reverse([Request|Acc])};
                _->Reply=case Mode of error->{error,eio};_->ok end,
                   From!{io_reply,Ref,Reply},
                   leader(Caller,Mode,[Request|Acc])
            end;
        finish->Caller!{self(),lists:reverse(Acc)}
    end.
