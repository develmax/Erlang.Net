#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1 -noshell
%% SPDX-License-Identifier: Apache-2.0
-mode(compile).

-define(WR,wrap_log_reader).
-define(DL,disk_log).
-define(LOG,"sample").

main([]) ->
    {ok,Version}=file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    "29.2.1"=string:trim(binary_to_list(Version)),
    {ok,[]}=file:list_dir("."),
    {ok,Root}=file:get_cwd(),
    Groups=[capture(Name,Setup,Commands,Root)||{Name,Setup,Commands}<-groups()],
    Calls=lists:usort([{M,F,length(A)}||{_,_,Rows}<-Groups,{{M,F,A},_}<-Rows,M=/=check]),
    Exports=lists:sort([{?WR,F,N}||{F,N}<-?WR:module_info(exports),F=/=module_info]),
    Exports=[C||C={?WR,_,_}<-Calls],
    Bytes=term_to_binary({Calls,Groups},[{minor_version,2}]),
    ok=file:write_file("disk_reader_contract.etf",Bytes,[exclusive]),
    io:format("~p groups ~p rows ~p exports ~p bytes~n",
              [length(Groups),lists:sum([length(R)||{_,_,R}<-Groups]),length(Calls),byte_size(Bytes)]).

capture(Name,Setup,Commands,Root) ->
    Folder=atom_to_list(Name),
    ok=file:make_dir(Folder),
    ok=file:set_cwd(Folder),
    try
        Files=setup(Setup),
        Owner=self(),
        {Pid,Ref}=spawn_monitor(fun()->
            {Rows,_}=lists:mapfoldl(fun one/2,undefined,Commands),
            Owner!{self(),Rows}
        end),
        Rows=receive
            {Pid,Results}->Results;
            {'DOWN',Ref,process,Pid,Reason}->exit({Name,Reason})
        after 14000->exit({timeout,Name}) end,
        receive {'DOWN',Ref,process,Pid,normal}->ok after 1000->exit({owner,Name}) end,
        Files=read_files(Files),
        io:format("~p ~p rows ~p files~n",[Name,length(Rows),length(Files)]),
        {Name,Files,Rows}
    after
        ok=file:set_cwd(Root)
    end.

one({M,F,A}=Command,State) ->
    Args=[expand(X,State)||X<-A],
    Observed=try exec(M,F,Args) of Result->{returned,Result}
             catch Class:Reason->{Class,Reason} end,
    Next=case Observed of
        {returned,{ok,WR}} when element(1,WR)=:=wrap_reader -> WR;
        {returned,{WR,_}} when element(1,WR)=:=wrap_reader -> WR;
        {returned,{WR,_,_}} when element(1,WR)=:=wrap_reader -> WR;
        _->State
    end,
    {{Command,strip(Observed)},Next}.

exec(check,listen,[]) ->
    undefined=ets:info(disk_log_names),
    disk_log_names=ets:new(disk_log_names,[named_table,set]),
    Pid=spawn_link(fun responder/0),
    true=ets:insert(disk_log_names,{known,Pid}),
    put(peer,Pid),
    {Dead,Ref}=spawn_monitor(fun()->ok end),
    receive {'DOWN',Ref,process,Dead,normal}->put(dead,Dead) end,
    ok;
exec(check,finish,[]) ->
    get(peer)!stop,
    true=ets:delete(disk_log_names),
    flush(0);
exec(check,other,[WR]) ->
    Parent=self(),
    spawn_link(fun()->
        Reply=try ?WR:chunk(WR,1) of R->{returned,R} catch C:E->{C,E} end,
        Parent!{self(),Reply}
    end),
    receive {_Pid,Response}->Response after 2000->exit(timeout) end;
exec(M,F,A) when M=:=?WR;M=:=?DL;M=:=disk_log_server -> apply(M,F,A).

responder() ->
    receive
        {From,Request} ->
            From!{disk_log,self(),{stale,disk_log_stopped}},
            From!{disk_log,self(),{short}},
            Reply=case Request of
                info -> [{file,"control"}];
                {chunk,_,[],65536} -> {{continuation,From,63,[]},[bin(right),bin(left)]};
                {chunk,_,[],3} -> {{continuation,From,{2,75},[]},[bin(3),bin(2),bin(1)],2};
                _ -> {observed,Request}
            end,
            From!{disk_log,self(),Reply},
            responder();
        stop -> ok
    end.

flush(N) ->
    receive
        {disk_log,_,{stale,disk_log_stopped}}->flush(N+1);
        {disk_log,_,{short}}->flush(N+1);
        {'DOWN',_,_,_,_}->exit(unflushed)
    after 0->N end.

expand(state,C)->C;
expand(owner,_)->self();
expand(peer,_)->get(peer);
expand(dead,_)->get(dead);
expand(T,C) when is_tuple(T)->list_to_tuple([expand(X,C)||X<-tuple_to_list(T)]);
expand([H|T],C)->[expand(H,C)|expand(T,C)];
expand(X,_)->X.

strip({file_descriptor,prim_file,#{owner:=Owner,handle:=H,r_buffer:=B,r_ahead_size:=0}=Data})
    when Owner=:=self(), is_reference(H), is_reference(B), H=/=B, map_size(Data)=:=4 ->
    Handles=case get(handles) of undefined->#{};Map->Map end,
    Id=maps:get(H,Handles,map_size(Handles)+1),
    put(handles,Handles#{H=>Id}),
    {file_descriptor,prim_file,Id};
strip(X) when is_pid(X) ->
    case X=:=self() of true->owner;false->X=get(peer),peer end;
strip(X) when is_tuple(X)->list_to_tuple([strip(Y)||Y<-tuple_to_list(X)]);
strip([H|T])->[strip(H)|strip(T)];
strip(X) when is_reference(X);is_map(X)->exit(unexpected_resource);
strip(X)->X.

setup(none)->[];
setup({real,File,Series})->
    {ok,fixture}=?DL:open([{name,fixture},{file,File},{type,wrap},{size,{4096,4}}]),
    try
        lists:foreach(fun({N,Values})->
            case N of 1->ok;_->ok=?DL:next_file(fixture) end,
            case Values of []->ok;_->ok=?DL:log_terms(fixture,Values) end
        end,lists:enumerate(Series)),
        ok=?DL:sync(fixture)
    after
        ok=?DL:close(fixture)
    end,
    {ok,Entries}=file:list_dir("."),
    capture_files([{F,1}||F<-lists:sort(Entries)]);
setup({raw,Entries})->
    lists:foreach(fun({File,Bin,_})->ok=file:write_file(File,Bin,[exclusive]) end,Entries),
    capture_files([{F,N}||{F,_,N}<-Entries]).

capture_files(Attrs)->
    read_files([begin
        Time={{2024,10,18},{11,20,N}},
        ok=file:change_time(File,Time),
        {File,<<>>,Time}
    end||{File,N}<-Attrs]).

read_files(Attrs)->
    [begin
        {ok,Bytes}=file:read_file(File),
        {ok,Info}=file:read_file_info(File),
        Time=element(6,Info),
        {File,Bytes,Time}
    end||{File,_,Time}<-Attrs].

w(F,A)->{?WR,F,A}.
d(F,A)->{?DL,F,A}.
check(F,A)->{check,F,A}.
open()->w(open,[?LOG]).
open(N)->w(open,[?LOG,N]).
close()->w(close,[state]).
chunk()->w(chunk,[state]).
chunk(N)->w(chunk,[state,N]).
cycle(Count)->[open()]++lists:duplicate(Count,chunk())++[close()].
file(N)->?LOG++"."++integer_to_list(N).
index(Cur,Size)->{?LOG++".idx",<<0,0:32,2,Cur:32,0:Size/unit:64>>,0}.
log(Values)->{Rows,_}=disk_log_1:logl(Values),[<<1,2,3,4,99,88,77,11>>,Rows].
bin(T)->term_to_binary(T,[{minor_version,2}]).
header(N,Values)->{file(N),log([bin(V)||V<-Values]),N}.
two(Extra)->{raw,[index(2,2),header(1,[a,b])|Extra]}.
two_rows()->[open(),chunk(),chunk(),close()].

groups()->
    [{control,none,protocol()},{decode,none,decode()},
     {missing,none,[open(),open(1),open(42),w(open,[bad]),w(open,[3]),w(open,[<<>>]),
                     w(open,[?LOG,bad]),w(chunk,[bad]),w(chunk,[bad,1]),w(close,[bad])]},
     {bad_index,{raw,[{?LOG++".idx",<<0,0,17>>,0}]},[open(),open(1)]},
     {empty,{real,?LOG,[[]]},cycle(2)++[open(1),chunk(),close(),open(2)]},
     {single,{real,?LOG,[[x,{second,2},<<"third">>]]},
        [w(open,[sample]),chunk(0),chunk(-1),chunk(bad),check(other,[state]),chunk(1),
         chunk(1),chunk(infinity),chunk(),close(),close(),open(0),open(-1),open(2),
         w(open,[sample,1]),chunk(),chunk(),close()]},
     {unicode,{real,[16#416,16#443,16#440,16#43D,16#430,16#43B],[[{unicode,[16#1F30D]}]]},
        [w(open,[[16#416,16#443,16#440,16#43D,16#430,16#43B]]),chunk(),chunk(),close()]},
     {several,{real,?LOG,[[first,1],[second,2],[third,3],[fourth,4]]},
        cycle(6)++[open(2),chunk(1),chunk(),chunk(),close(),open(5)]},
     {rotated,{real,?LOG,[[1],[2],[3],[4],[5],[6]]},
        cycle(5)++[open(1),chunk(),chunk(),close()]},
     {live_index,{raw,[index(3,2),header(1,[first]),header(2,[second]),header(3,[third])]},
        cycle(5)++[open(3),chunk(),chunk(),close(),open(4)]},
     {not_log,{raw,[index(1,1),{file(1),<<0:80>>,0}]},[open(),open(1)]},
     {short,{raw,[index(1,1),{file(1),<<1,2>>,0}]},[open(),open(1)]},
     {missing_one,{raw,[index(1,1)]},[open(),open(1)]},
     {missing_two,two([]),two_rows()},
     {bad_two,two([{file(2),<<0:24>>,2}]),two_rows()},
     {older_two,two([{file(2),log([bin(c)]),0}]),two_rows()},
     {empty_between,{raw,[index(4,4),header(1,[a]),header(2,[]),header(3,[]),header(4,[b])]},cycle(3)},
     {empty_then_missing,{raw,[index(3,3),header(1,[a]),header(2,[])]},two_rows()},
     {forged,none,continuations()},
     {recover,{raw,[index(1,1),{file(1),log([bin(a),<<1,2,3>>,bin(b),bin(c)]),1}]},cycle(4)},
     {skip,{raw,[index(1,1),{file(1),log([<<1>>,<<2>>,bin({after_bad,3})]),1}]},cycle(3)},
     {torn,{raw,[index(1,1),{file(1),[log([bin(one)]),<<0,1,2>>],1}]},cycle(3)},
     {large,{raw,[index(1,1),{file(1),log([bin(binary:copy(<<97>>,65532)),bin(last)]),1}]},cycle(3)}].

protocol()->
    C={continuation,peer,{3,444},<<0:64>>},
    B={continuation,owner,123,[]},
    [{disk_log_server,get_log_pid,[absent]},d(info,[absent]),check(listen,[]),
     {disk_log_server,get_log_pid,[known]},{disk_log_server,get_log_pid,[absent]},
     d(info,[known]),d(chunk,[known,start]),d(bchunk,[known,start]),
     d(chunk,[known,start,3]),d(bchunk,[known,start,3]),d(chunk,[absent,start]),
     d(chunk,[ignored,C,1]),d(bchunk,[ignored,C,4]),d(chunk_step,[known,start,2]),d(chunk_step,[absent,C,-2]),
     d(chunk,[ignored,{continuation,dead,0,[]},1]),d(chunk_info,[C]),d(chunk_info,[bad]),
     d(chunk_info,[{continuation,not_a_pid,1,[]}]),d(chunk,[known,bad,1]),d(bchunk,[known,bad]),
     d(chunk_step,[known,bad,2]),d(chunk_step,[known,start,bad]),d(chunk,[known,start,0]),
     d(bchunk,[known,start,-3]),d(ichunk_end,[{B,[<<1>>]},known]),
     d(ichunk_end,[{{continuation,owner,{4,7},[]},[<<1>>]},known]),check(finish,[])].

decode()->
    B={continuation,owner,100,<<42>>},
    Data=[bin(X)||X<-[x,1 bsl 155,[a,b],{last,3}]],
    [d(ichunk_end,[Result,absent])||Result<-
     [eof,{error,badarg},{bad,[]},{B,[]},{B,Data},{B,Data,0},{B,Data,21},{B,[],5},{B,[],-1},
      {B,[bin(a),<<0>>,bin(c)],4},{{continuation,owner,{2,88},[]},[bin(b),bin(a),<<1,2>>],0},
      {B,[<<1>>,bin({'EXIT',ignored})],2},{B,[<<1>>,bin([a])],0},{B,[<<2>>]}, {B,[bad],0},
      {B,Data,0.0},{B,Data,0.5},{B,Data,bad},{B,Data,-0.0},
      {B,[<<1:1>>],0},{B,[<<1,3>>],0.5},{{continuation,owner,{2,90.5},[]},[bin(b),<<1>>],1},
      {{continuation,owner,2.0,[]},[<<1>>],0},{B,[bin(c)|bad],1},{B,not_a_list,0},{B,[bad,<<1>>],2}]].

continuations()->
    {Fields,_}=disk_log_1:logl([bin(one),bin(two)]),
    Bytes=iolist_to_binary(Fields),
    [w(chunk,[{wrap_reader,unused,C,?LOG,1,unknown,one},1])||C<-
        [bad,{continuation,owner,0},{continuation,owner,0,<<1,2>>},
         {continuation,owner,byte_size(Bytes),Bytes},{continuation,owner,0,<<0:64>>}]].
