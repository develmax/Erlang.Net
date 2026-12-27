#!/usr/bin/env escript
%%! +S 2:2 +A 2
%% SPDX-License-Identifier: Apache-2.0
%% Run from a fresh disposable directory. Only generated basenames are used.
-mode(compile).
-include_lib("kernel/include/file.hrl").

main([Output]) ->
    {win32,nt} = os:type(),
    "29" = erlang:system_info(otp_release),
    ok = logger:set_primary_config(level,emergency),
    {ok,[]} = file:list_dir("."),
    ok = file:make_dir("dir"),
    Exports = lists:sort(file:module_info(exports)--[{module_info,0},{module_info,1}]),
    Specs = groups(),
    Rows = [{Name,[{Op,observe(Op)} || Op <- Ops]} || {Name,Ops} <- Specs],
    Cases = lists:sum([length(Ops) || {_,Ops} <- Rows]),
    Errors = length([ok || {_,Ops} <- Rows, {_,{exception,_,_}} <- Ops]),
    Final = snapshot(),
    Bin = term_to_binary({Exports,Rows,Final},[deterministic]),
    ok = file:write_file(Output,Bin,[exclusive]),
    io:format("~p signatures, ~p groups, ~p calls, ~p caught exceptions~n",
        [length(Exports),length(Specs),Cases,Errors]).

snapshot() ->
    {ok,Entries} = file:list_dir("."),
    [{Name,file:read_file(Name)} || Name <- lists:sort(Entries), Name =/= "dir"].

observe({io_request,request,[Request]}) ->
    Ref = make_ref(),
    get(fd) ! {io_request,self(),Ref,Request},
    receive {io_reply,Ref,Reply} -> Reply
    after 15000 -> exit(io_reply_timeout)
    end;
observe({M,F,Args}) ->
    Values = [arg(A) || A <- Args],
    try apply(M,F,Values) of
        {ok,D} when F =:= open ->
            put(fd,D),
            {ok,shape(D)};
        {ok,#file_info{size=S,type=T,access=A,mode=Mode}} ->
            {ok,{S,T,A,Mode}};
        B when M =:= prim_buffer, F =:= new ->
            put(buf,B), is_reference(B);
        Other -> Other
    catch Class:Reason -> {exception,Class,Reason}
    end.

arg('$fd') -> get(fd);
arg('$buf') -> get(buf);
arg('$self') -> self();
arg({p,Name}) -> Name;
arg({b,Name}) -> unicode:characters_to_binary(Name);
arg({deep,Name}) -> [[],[Name],[]];
arg(A) -> A.

shape(D) when is_pid(D) -> process;
shape({file_descriptor,raw_file_io_list,Private}) -> {list,shape(Private)};
shape({file_descriptor,prim_file,#{handle:=H,owner:=Owner}=Map}) ->
    {prim_file,is_reference(H),Owner=:=self(),lists:sort(maps:keys(Map)),
        maps:get(r_ahead_size,Map,undefined),is_reference(maps:get(r_buffer,Map,undefined))}.

groups() ->
    P={p,"data.bin"}, Q={b,"data.bin"}, Missing={p,"missing"}, Folder={p,"dir"},
    U=[16#444,16#430,16#439,16#43B,16#1F4A1,$.,$a],
    Bmp=[16#444,16#430,16#439,16#43B,$.,$a],
    Body = <<"ab\r\nc\nlast">>,
    [{whole,[
        {net_kernel,dflag_unicode_io,['$self']}, {net_kernel,dflag_unicode_io,[unexpected]},
        {file,read_file,[Missing]}, {file,read_file,[Missing,[raw]]},
        {file,open,[Missing,[read]]},{file,open,[Missing,[read,raw]]},
        {file,read_file,[Folder]},{file,read_file,[Folder,[raw]]},
        {file,write_file,[Folder,Body]},
        {file,write_file,[P,[<<"ab">>,[13,10],<<"c\n">>|<<"last">>]]},
        {file,read_file,[P]}, {file,read_file,[Q,[raw]]},
        {file,read_file,[{deep,"data.bin"}]}, {file,read_file,[{deep,"data.bin"},[raw]]},
        {file,read_file,[P,[unexpected]]}, {file,read_file,[P,raw]},
        {file,read_file,[42]},{file,read_file,[42,[raw]]},
        {file,read_file,[<<"bad",0,"name">>]}, {file,read_file,[[97,0,98],[raw]]},
        {file,write_file,[P,[1,256]]},{file,write_file,[P,[<<7>>,bad],[raw]]},
        {file,write_file,[P,<<1:1>>,[]]}, {file,write_file,[P,<<"x">>,[exclusive]]},
        {file,read_file,[P]}, {file,read_file_info,[P]},
        {file,write_file,[{p,U},<<0,1,255>>]}, {file,read_file,[{b,U}]},
        {file,read_file,[{p,U},[raw]]}, {file,write_file,[{b,U},[2,3],[raw,append]]},
        {file,read_file,[{p,U}]}, {file,write_file,[{p,U},[],[append]]},
        {file,delete,[{b,U},[raw]]},{file,read_file,[{p,U}]},
        {file,write_file,[{p,Bmp},<<"text">>]}, {file,read_file,[{b,Bmp}]},
        {file,read_file,[{p,Bmp},[raw]]}, {file,open,[{p,Bmp},[raw,read,binary]]},
        {file,read,['$fd',5]}, {file,close,['$fd']},
        {file,open,[{b,Bmp},[read]]}, {file,read,['$fd',4]}, {file,close,['$fd']},
        {file,delete,[{p,Bmp}]},
        {file,write_file,[{p,"empty"},[]]}, {file,read_file,[{p,"empty"}]},
        {file,read_file,[{p,"empty"},[raw]]},
        {file,make_dir,[Folder]}, {file,read_file,[{p,"data.bin/child"}]},
        {file,write_file,[{p,"absent/child"},Body]},
        {file,write_file,[P,<<"X">>,[append]]},{file,read_file,[Q]},
        {file,write_file,[P,Body,[raw]]},{file,read_file,[Q]}
    ]},
    {paths,[
        {file,copy,[P,{p,"partial"},4]}, {file,read_file,[{p,"partial"}]},
        {file,copy,[P,{p,"full"}]}, {file,read_file,[{p,"full"}]},
        {file,rename,[{p,"full"},{b,"new"}]}, {file,read_file,[{p,"full"}]},
        {file,read_file,[{p,"new"}]}, {file,delete,[{p,"new"}]},
        {file,delete,[{p,"new"}]}, {file,delete,[{p,"new"},[raw]]},
        {file,rename,[Missing,{p,"new"}]}, {file,del_dir,[P]}, {file,delete,[Folder]},
        {file,make_dir,[{p,"dir/nested"}]}, {file,del_dir,[Folder]},
        {file,write_file,[{p,"dir/nested/note"},[42]]},
        {file,del_dir_r,[{p,"dir/nested"}]}, {file,list_dir,[Folder]}
    ]},
    {rights,[
        {file,change_mode,[P,8#400]}, {file,read_file_info,[P]},
        {file,read_file,[P]}, {file,open,[P,[raw,write]]}, {file,open,[P,[write]]},
        {file,write_file,[P,<<"wrong">>]}, {file,write_file,[P,<<"wrong">>,[raw]]},
        {file,read_file,[P]}, {file,change_mode,[P,8#600]},
        {file,read_file_info,[P]}, {file,write_file,[P,Body]},
        {file,change_mode,[Missing,8#600]}, {file,change_mode,[P,bad]},
        {file,write_file_info,[P,#file_info{mtime=1577934245},[raw,{time,posix}]]},
        {file,write_file_info,[P,#file_info{mtime={{2020,1,2},{3,4,5}}},[{time,universal}]]},
        {file,read_file_info,[P,[{time,unknown}]]}
    ]}] ++
    [{Name,reads(P,Ms)} || {Name,Ms} <- modes()] ++
    [{Name,writes(P,Ms)} || {Name,Ms} <- modes()] ++
    [{Name,errors(P,Ms)} || {Name,Ms} <- modes()] ++
    [{Name,indirect(P,Ms)} || {Name,Ms} <- modes()] ++
    [{Name,directory(P,Folder,Missing,Ms)} || {Name,Ms} <- modes()] ++
    [{vectors,buffer()}] ++ encodings(P) ++
    [{wire,wire(P)}, {units,units()}].

wire(P) ->
    [{file,write_file,[P,<<"abcd\r\nef">>]},
     {file,open,[P,[read,write,binary]]}] ++
    [{io_request,request,[Request]} || Request <-
        [{get_chars,[],2},{get_line,[]},{put_chars,"XY"},
         {put_chars,erlang,atom_to_list,[sample]},
         {put_chars,unicode,erlang,integer_to_list,[42]},
         {put_chars,latin1,erlang,length,[[]]},
         {put_chars,latin1,erlang,error,[oops]},
         {put_chars,latin1,erlang,throw,["abc"]},
         {requests,[]},
         {requests,[{requests,[{put_chars,"Z"}]},getopts]},
         {requests,[{put_chars,"Y"},bad,{put_chars,"no"}]},
         {requests,[{setopts,[list]},{get_line,[]}]},
         unexpected]] ++
    [{file,position,['$fd',bof]},{file,read,['$fd',64]},
     {file,close,['$fd']},{file,read_file,[P]}].

units() ->
    Prefixes = lists:append([begin
        Bin = unicode:characters_to_binary([$a,16#435,16#1F4A1,$z], unicode, Encoding),
        [{binary:part(Bin,0,Size),Encoding} || Size <- lists:seq(0,byte_size(Bin))]
    end || Encoding <- [utf8,unicode,{utf16,big},{utf16,little},{utf32,big},{utf32,little}]]),
    Others = [{B,utf8} || B <- [<<128>>,<<$a,128>>,<<$a,$b,255>>,<<16#c0>>,<<16#c0,16#80>>,
                   <<16#e0,16#80>>,<<16#f7,16#80,16#80>>,<<16#ff>>,<<1:1>>,bad]] ++
        [{<<16#dc>>,{utf16,big}}, {<<16#d8,0,$a>>,{utf16,big}},
         {<<16#fe,16#ff,0>>,{utf32,little}},{<<0,0,16#d8>>,{utf32,big}},
         {<<1,0,0>>,{utf32,big}}, {<<1>>,bad}, {<<1>>,latin1}, {<<>>,bad}],
    [{file_io_server,count_and_find,[B,N,E]} || {B,E} <- Prefixes ++ Others,
        N <- [-1,0,1,2,3,4,5]] ++
    [{file_io_server,count_and_find,[<<"abc">>,N,utf8]} || N <- [bad,1.0,2.5,1 bsl 100]].

modes() ->
    [{raw_list,[raw]}, {raw_binary,[raw,binary]}, {raw_ahead,[raw,binary,{read_ahead,4}]},
     {device_list,[]}, {device_binary,[binary]}, {device_ahead,[binary,read_ahead]}].

reads(P,Ms) ->
    [{file,open,[P,[read|Ms]]},
     {file,read,['$fd',0]}, {file,read,['$fd',1]}, {file,position,['$fd',cur]},
     {file,read_line,['$fd']}, {file,read_line,['$fd']}, {file,read_line,['$fd']},
     {file,read_line,['$fd']}, {file,read,['$fd',0]},
     {file,read_file_info,['$fd']}, {file,read_file_info,['$fd',[{time,posix}]]},
     {file,position,['$fd',bof]}, {file,pread,['$fd',4,1]}, {file,position,['$fd',cur]},
     {file,pread,['$fd',0,0]}, {file,position,['$fd',cur]},
     {file,pread,['$fd',[{1,3},{8,9},{22,1}]]},{file,position,['$fd',cur]},
     {file,position,['$fd',{eof,-2}]}, {file,read,['$fd',9]},
     {file,position,['$fd',{cur,-1}]}, {file,read,['$fd',1]},
     {file,close,['$fd']}, {file,close,['$fd']}, {file,read,['$fd',1]}].

writes(P,Ms) ->
    [{file,write_file,[P,<<"0123456789">>]}, {file,open,[P,[read,write|Ms]]},
     {file,read,['$fd',2]}, {file,write,['$fd',[65,<<"B">>]]}, {file,position,['$fd',cur]},
     {file,pwrite,['$fd',0,<<"C">>]}, {file,position,['$fd',cur]},
     {file,pwrite,['$fd',[{4,<<"D">>},{6,[$E]}]]}, {file,position,['$fd',cur]},
     {file,pwrite,['$fd',[{2,[$X]},{-1,<<"Y">>}]]}, {file,read_file,[P]},
     {file,position,['$fd',4]}, {file,truncate,['$fd']}, {file,read_file,[P]},
     {file,sync,['$fd']}, {file,datasync,['$fd']}, {file,advise,['$fd',0,1,normal]},
     {file,allocate,['$fd',0,1]}, {file,close,['$fd']},
     {file,open,[P,[append|Ms]]}, {file,position,['$fd',bof]},
     {file,write,['$fd',<<"Z">>]}, {file,position,['$fd',cur]},
     {file,close,['$fd']}, {file,read_file,[P]}].

errors(P,Ms) ->
    [{file,open,[P,[read|Ms]]}, {file,position,['$fd',-1]},
     {file,pread,['$fd',-1,1]}, {file,pread,['$fd',0,-1]},
     {file,write,['$fd',<<"x">>]}, {file,position,['$fd',cur]}, {file,close,['$fd']},
     {file,open,[P,[write|Ms]]}, {file,read,['$fd',0]},
     {file,read,['$fd',1]}, {file,write,['$fd',<<"x">>]},
     {file,close,['$fd']}, {file,read_file,[P]}].

indirect(P,Ms) ->
    [{file,write_file,[P,<<3:32,10:32,0,0,"XYZ">>]}, {file,open,[P,[read|Ms]]},
     {file,ipread_s32bu_p32bu,['$fd',0,2]}, {file,position,['$fd',cur]},
     {file,ipread_s32bu_p32bu,['$fd',0,3]}, {file,position,['$fd',cur]},
     {file,ipread_s32bu_p32bu,['$fd',0,infinity]}, {file,position,['$fd',cur]},
     {file,ipread_s32bu_p32bu,['$fd',0,1 bsl 31]}, {file,position,['$fd',cur]},
     {file,ipread_s32bu_p32bu,['$fd',11,infinity]}, {file,position,['$fd',cur]},
     {file,close,['$fd']}].

directory(P,Folder,Missing,Ms) ->
    [{file,open,[P,[directory|Ms]]}, {file,open,[Missing,[directory|Ms]]},
     {file,open,[Folder,[directory|Ms]]}, {file,read_file_info,['$fd']},
     {file,position,['$fd',cur]},{file,read,['$fd',1]}, {file,close,['$fd']}].

buffer() ->
    [{prim_buffer,new,[]}, {prim_buffer,size,['$buf']},
     {prim_buffer,write,['$buf',[<<"abc">>,<<"def">>]]},
     {prim_buffer,find_byte_index,['$buf',$e]}, {prim_buffer,find_byte_index,['$buf',0]},
     {prim_buffer,read,['$buf',2]}, {prim_buffer,skip,['$buf',1]},
     {prim_buffer,read_iovec,['$buf',3]}, {prim_buffer,try_lock,['$buf']},
     {prim_buffer,try_lock,['$buf']}, {prim_buffer,unlock,['$buf']},
     {prim_buffer,write,['$buf',[binary:copy(<<65>>,2100),binary:copy(<<42>>,720)]]},
     {prim_buffer,read_iovec,['$buf',2170]}, {prim_buffer,size,['$buf']},
     {prim_buffer,wipe,['$buf']}, {prim_buffer,size,['$buf']},
     {prim_buffer,read,['$buf',1]}, {prim_buffer,skip,['$buf',1]}].

encodings(P) ->
    [{encoding,[
        {file,write_file,[P,unicode:characters_to_binary([233,13,10,65,10],unicode,Enc)]},
        {file,open,[P,[read,{encoding,Enc}|Opts]]},
        {io,request,['$fd',getopts]},
        {file,read,['$fd',1]}, {file,position,['$fd',cur]},
        {file,read_line,['$fd']}, {file,read_line,['$fd']}, {file,read_line,['$fd']},
        {file,close,['$fd']},
        {file,open,[P,[write,{encoding,Enc}|Opts]]},
        {file,write,['$fd',<<233,65>>]}, {file,close,['$fd']},
        {file,read_file,[P]}]} || Enc <- [latin1,unicode,utf8,utf16,{utf16,little},utf32,{utf32,little}],
             Opts <- [[],[binary]]] ++
    [{unicode_errors,[
        {file,open,[P,[{encoding,unknown}]]},
        {file,write_file,[P,<<"A",255>>]}, {file,open,[P,[read,unicode]]},
        {file,read,['$fd',1]}, {file,read,['$fd',1]}, {file,read,['$fd',1]}, {file,close,['$fd']},
        {file,write_file,[P,<<195>>]}, {file,open,[P,[read,unicode,binary]]},
        {file,read,['$fd',1]}, {file,close,['$fd']},
        {file,write_file,[P,<<208,164>>]}, {file,open,[P,[read,unicode]]},
        {file,read_line,['$fd']},{file,close,['$fd']},
        {file,open,[P,[read,binary]]}, {io,request,['$fd',{setopts,[{encoding,unicode},list]}]},
        {io,request,['$fd',getopts]}, {io,request,['$fd',{get_chars,unicode,'',1}]},
        {file,close,['$fd']}
    ]}].
