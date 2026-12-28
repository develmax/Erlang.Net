#!/usr/bin/env escript
%%! +S 2:2 +A 2 -noshell
%% Corresponding source OTP-29.2.1 erts/preloaded/src/prim_zip.erl.
-mode(compile).

main([]) ->
    "29" = erlang:system_info(otp_release),
    {ok,V}=file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    "29.2.1" = string:trim(binary_to_list(V)),
    [] = filelib:wildcard("*.zip"),
    Exports=lists:sort(prim_zip:module_info(exports)--[{module_info,0},{module_info,1}]),
    Archives=archives(),
    Modes=[keep,drop,rename,expand,replace,stop,late_stop,invalid_continue,
        invalid_include,invalid_result,invalid_list,improper,raise,exit,throw,throw_marker],
    Scenarios=[
        {direct,direct()},
        {split,split_cases()},
        {memory,[{Name,Bytes} || {Name,Bytes}<-Archives]},
        {disk,[{Name,Bytes} || {Name,Bytes}<-Archives]},
        {open_filter,Modes},
        {fold_filter,Modes},
        {input,input_cases()},
        {actor,[memory,disk]},
        {roundtrip,[info,input]}
    ],
    Main=proplists:get_value(normal,Archives),
    Results=[{Group,[{X,observe(fun()->probe(Group,X,Main) end)} || X<-Cases]} || {Group,Cases}<-Scenarios],
    lists:foreach(fun({G,R})->io:format("~p ~p~n",[G,length(R)]) end,Results),
    io:format("~p observations~n",[lists:sum([length(R)||{_,R}<-Results])]),
    [] = filelib:wildcard("*.zip"),
    ok=file:write_file("prim_zip_contract.etf",term_to_binary({Exports,Main,Results},[{minor_version,2}])).

observe(F) ->
    try {returned,F()} catch Class:Reason -> {raised,Class,Reason} end.

direct() ->
    [{open,[A]} || A<-[42,#{},x,<<>>,{"n",x},{<<"n">>,<<>>},{[],<<1:1>>},nil]] ++
    [{open,[not_fun,start,x]},{foldl,[not_fun,start,bad]},
     {close,[x]},{close,[{primzip,[],z,nil}]},{close,[{primzip,[],none,broken,s}]}].

split_cases() ->
    Samples=[[],[1],[1,2,3],[256,-17],[[1,2],<<3,4,5>>,6],
       [[],[1,<<2,3>>],<<4>>|<<5,6>>],[1,2|<<3,4>>],
       <<1,2,3,4>>, [<<>>, <<0,1>>], [<<1:1>>], [[999]], [invalid],[3|bad], bad],
    [{L,R,P} || L<-[[],<<>>,[left]], R<-Samples, P<-[-1,0,1,2,3,4,6,9]] ++
    [{[],[1],X} || X<-[1.0,0.0,foo,1 bsl 72]] ++
    [{prefix,[<<1,2>>],X} || X<-[1.0,1.5,bad,-1]].

input_cases() ->
    S={1,<<5,6,7,8>>},
    [{C,S} || C<-[{read,0},{read,1},{read,7},{read,-1},{read,a},
      {pread,1,2},{pread,4,0},{pread,5,1},{pread,-1,2},{pread,1,4},{pread,bad,3},
      {seek,bof,-2},{seek,cur,-3},{seek,eof,-2},{seek,bad,1},
      {write,[1,[<<2,3>>],4]},{pwrite,0,<<"xy">>},{pwrite,4,[101]},{pwrite,5,[101]},
      {open,{"n",<<4>>},[]},{open,<<1,2>>,[]},{open,"n",[]},
      close,{close,filename},bad,{file_info,other}]] ++
    [{{read,3},S1} || S1<-[{-1,<<1,2>>},{2,<<1,2>>},{6,<<1,2>>}]].

probe(direct,{F,A},_) -> apply(prim_zip,F,A);
probe(split,{L,R,P},_) -> prim_zip:splitter(L,R,P);
probe(memory,{_,B},_) -> regular({"m",B});
probe(disk,{_,B},_) -> disk(B,fun regular/1);
probe(open_filter,Mode,B) -> finish(prim_zip:open(filter(Mode),[],{"m",B}));
probe(fold_filter,Mode,B) ->
    {ok,P,undefined}=prim_zip:open({"m",B}),
    try summary(prim_zip:foldl(filter(Mode),[],P)) after ok=prim_zip:close(P) end;
probe(input,{Command,State},B) ->
    {ok,P,undefined}=prim_zip:open({"m",B}),
    try (element(4,P))(Command,State) after ok=prim_zip:close(P) end;
probe(actor,memory,B) -> actor({"m",B});
probe(actor,disk,B) -> disk(B,fun actor/1);
probe(roundtrip,Mode,B) ->
    {ok,P,undefined}=prim_zip:open({"m",B}),
    try
        [{primzip_file,_,I,_}|_]=element(2,P),
        F=case Mode of info->I; input->element(4,P) end,
        G=binary_to_term(term_to_binary(F)),
        {G=:=F,callback(G),case Mode of info->G(); input->G({read,2},{1,<<1,2,3>>}) end}
    after ok=prim_zip:close(P) end.

disk(B,F) ->
    File="prim-zip-"++[16#3bb]++".zip",
    ok=file:write_file(File,B,[exclusive]),
    try F(File) after ok=file:delete(File) end.

regular(Source) -> finish(prim_zip:open(Source)).
finish({ok,P,_}=Result) ->
    R=summary(Result),
    Closed=observe(fun()->prim_zip:close(P) end),
    Late=case element(2,P) of []->[]; [First|_]->entry(First) end,
    {R,Closed,Late,observe(fun()->prim_zip:close(P) end)};
finish(Error) -> Error.

summary({ok,{primzip,Files,Z,Input,State},Acc}) ->
    Shape=case State of
        {At,B} when is_binary(B)->{At,byte_size(B)};
        {file_descriptor,prim_file,#{owner:=Pid}}->{disk,Pid=:=self()}
    end,
    {ok,is_reference(Z),callback(Input),Shape,Acc,[entry(X)||X<-Files]};
summary(Error) -> Error.
callback(F) when is_function(F) ->
    [erlang:fun_info(F,K)||K<-[module,name,index,arity]] ++
      [{captured,length(element(2,erlang:fun_info(F,env)))}];
callback(X) -> X.
entry({primzip_file,N,I,B}) ->
    {N,callback(I),observe(I),callback(B),observe(B)}.

filter(Mode) ->
    fun({N,I,B},Acc) ->
        Next=[{N,observe(I),observe(B)}|Acc],
        case Mode of
            keep -> {true,true,Next};
            drop -> {true,false,Next};
            rename -> {true,{true,{renamed,N}},Next};
            expand -> {true,[true,[false,{true,{copy,N}}],[],{true,also,I,B}],Next};
            replace -> {true,{true,N,bad_info,bad_bin},Next};
            stop -> {false,true,Next};
            late_stop -> {Acc=:=[],false,Next};
            invalid_continue -> {bad,true,Next};
            invalid_include -> {true,invalid,Next};
            invalid_result -> invalid;
            invalid_list -> {true,[true,invalid],Next};
            improper -> {true,[true|bad],Next};
            raise -> erlang:error(example);
            exit -> exit(example);
            throw -> throw({example,N});
            throw_marker -> throw({filter_fun_throw,{example,N}})
        end
    end.

actor(Source) ->
    {ok,P,undefined}=prim_zip:open(Source),
    Self=self(),
    {Pid,Ref}=spawn_monitor(fun()->
        receive {check,{primzip,Files,_,_,_}}->
            Self!{reply,self(),[entry(F)||F<-Files]}
        end
    end),
    Pid!{check,P},
    Rows=receive {reply,Pid,R}->R after 5000->error(timeout) end,
    receive {'DOWN',Ref,process,Pid,normal}->ok after 5000->error(timeout) end,
    {Rows,summary({ok,P,undefined}),prim_zip:close(P)}.

archives() ->
    Files=[{<<"src/a">>,0,0,<<"hello">>},
       {<<"src/b">>,8,0,binary:copy(<<"header:abcdefghijklmn">>,19)},
       {<<"src/">>,0,0,<<>>},
       {<<"src/",16#CE,16#BB>>,8,16#800,<<"omega">>}],
    Packed=archive(Files,<<"central comment">>),
    Single=archive([hd(Files)],<<>>),
    Empty=archive([],<<>>),
    {Central,4}=binary:match(Packed,<<16#02014b50:32/little>>),
    {Footer,4}=binary:match(Packed,<<16#06054b50:32/little>>),
    OneEntry=46+byte_size(element(1,hd(Files)))+3+2,
    [{normal,Packed},{empty,Empty},{empty_comment,archive([],<<"xy">>)},
     {long_comment,archive(Files,binary:copy(<<"C">>,221))},
     {trailing,<<Packed/binary,0>>},
     {small,<<1,2,3>>},{empty_bytes,<<>>},{noise,<<0:1600>>},
     {no_end,put32(Packed,Footer,0)},
     {bad_comment,put16(Packed,Footer+20,99)},
     {bad_start,put32(Packed,Footer+16,1)},
     {short_directory,put32(Packed,Footer+12,12)},
     {wrong_count,put16(Packed,Footer+10,5)},
     {zero_count,put16(Packed,Footer+10,0)},
     {bad_first,put32(Packed,Central,0)},
     {bad_second,put32(Packed,Central+OneEntry,0)},
     {bad_filename,put16(Packed,Central+28,65000)},
     {bad_local,put32(Packed,0,0)},
     {bad_skip,put16(Packed,26,2000)},
     {bad_crc,put32(Packed,Central+16,0)},
     {ignore_size,put32(Packed,Central+20,9999)},
     {size_only,put32(Packed,Central+24,16#ffffffff)},
     {bad_offsets,put32(Packed,Central+OneEntry+42,2)},
     {unknown_method,put16(Single,8,77)},
     {bad_deflate,put16(Single,8,8)},
     {empty_name,archive([{<<>>,0,0,<<"bytes">>}],<<>>)},
     {descriptor,archive([{<<"with-descriptor">>,0,8,<<"abcdef">>}],<<>>)},
     {first_descriptor,archive([{<<"x">>,8,8,<<"abcdef">>}],<<>>)},
     {legacy_date,put16(put16(Packed,Central+12,16#ffff),Central+14,0)},
     {large_count,put16(Empty,10,16#ffff)},
     {invalid_name,archive([{<<0,250,255,1>>,0,16#800,<<"binary">>}],<<>>)}].

put16(B,At,Word) ->
    <<L:At/binary,_:16,R/binary>>=B,
    <<L/binary,Word:16/little,R/binary>>.
put32(B,At,Word) ->
    <<L:At/binary,_:32,R/binary>>=B,
    <<L/binary,Word:32/little,R/binary>>.

archive(Files,Comment) ->
    {L,C}=lists:foldl(fun member/2,{<<>>,<<>>},Files),
    Count=length(Files),
    <<L/binary,C/binary,16#06054b50:32/little,0:32,Count:16/little,Count:16/little,
      (byte_size(C)):32/little,(byte_size(L)):32/little,(byte_size(Comment)):16/little,Comment/binary>>.

member({Name,Method,Flags,Data},{L,C}) ->
    Encoded=case Method of 8->zlib:zip(Data); 0->Data end,
    H= <<20:16/little,Flags:16/little,Method:16/little,16#9c9c:16/little,16#5ad9:16/little,
       (erlang:crc32(Data)):32/little,(byte_size(Encoded)):32/little,(byte_size(Data)):32/little,
       (byte_size(Name)):16/little,3:16/little>>,
    Desc=case Flags band 8 of 8-><<0:96>>; _-><<>> end,
    {<<L/binary,16#04034b50:32/little,H/binary,Name/binary,"xyz",Desc/binary,Encoded/binary>>,
     <<C/binary,16#02014b50:32/little,20:16/little,H/binary,2:16/little,0:16,0:16,0:32,
        (byte_size(L)):32/little,Name/binary,"xyz","cc">>}.
