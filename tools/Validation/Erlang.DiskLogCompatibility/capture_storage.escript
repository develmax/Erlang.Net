#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1 -noshell
%% Fresh private working directory only. Every file is synthetic.
-mode(compile).
-define(D,disk_log_1).

main([]) ->
    "29"=erlang:system_info(otp_release),
    {ok,V}=file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    "29.2.1"=string:trim(binary_to_list(V)),
    {win32,_}=os:type(),
    {ok,[]}=file:list_dir("."),
    {ok,Root}=file:get_cwd(),
    Exports=lists:sort([MFA||{F,_}=MFA<-?D:module_info(exports),F=/=module_info]),
    44=length(Exports),
    Groups=[group(Name,Calls,Root)||{Name,Calls}<-groups()],
    Used=lists:usort([{F,length(A)} || {_,Rows,_}<-Groups,{{_,?D,F,A},_}<-Rows]),
    Exports=Used,
    Packet=term_to_binary({Exports,Groups},[{minor_version,2}]),
    ok=file:write_file("disk_storage_contract.etf",Packet,[exclusive]),
    io:format("~p groups ~p operations ~p bytes~n",[length(Groups),lists:sum([length(R)||{_,R,_}<-Groups]),byte_size(Packet)]).

group(Name,Commands,Root) ->
    Path=atom_to_list(Name),
    ok=file:make_dir(Path),
    ok=file:set_cwd(Path),
    try
        Device=spawn(fun()->device([]) end),
        Owner=self(),
        {Pid,Ref}=spawn_monitor(fun()->
            true=group_leader(Device,self()),
            {Rows,_}=lists:mapfoldl(fun one/2,{none,undefined},Commands),
            Owner!{self(),Rows}
        end),
        Rows=receive
            {Pid,Results}->Results;
            {'DOWN',Ref,process,Pid,Reason}->exit({Name,Reason})
        after 10000->exit({timeout,Name}) end,
        receive {'DOWN',Ref,process,Pid,normal}->ok after 1000->exit({owner,Name}) end,
        Device!{finish,self()},
        Requests=receive {Device,Req}->Req after 2000->exit({device,Name}) end,
        io:format("~p ~p ~p requests~n",[Name,length(Rows),length(Requests)]),
        {Name,Rows,Requests}
    after
        ok=file:set_cwd(Root)
    end.

device(Acc) ->
    receive
        {io_request,From,Tag,Request} ->
            Reply=case Request of
                {put_chars,unicode,io_lib,format,[_Format,_Args]} -> ok;
                _ -> {error,request}
            end,
            From!{io_reply,Tag,Reply},
            device([Request|Acc]);
        {finish,From} -> From!{self(),lists:reverse(Acc)}
    end.

one({Path,M,F,A}=Command,{Current,Previous}) ->
    Args=[expand(X,Current,Previous)||X<-A],
    try exec(M,F,Args) of
        Result ->
            State=case Path of keep->Current;_->at(Result,Path) end,
            {{Command,{returned,strip(Result)}},{State,Result}}
    catch
        Class:Reason->
            keep=Path,
            {{Command,{Class,strip(Reason)}},{Current,undefined}}
    end.

exec(?D,F,A) -> apply(?D,F,A);
exec(file,F,A) -> apply(file,F,A);
exec(check,timer,[]) ->
    Pid=self(),
    receive {Pid,write_cache}->ok after 4500->exit(no_cache_timer) end;
exec(check,dictionary,[]) -> get(write_cache_timer_is_running).

at(Result,[]) -> Result;
at(Result,[N|T]) -> at(element(N,Result),T).

expand(state,C,_) -> C;
expand({stored,Path},C,_) -> at(C,Path);
expand({prev,Path},_,P) -> at(P,Path);
expand({repeat,B,N},_,_) -> binary:copy(<<B>>,N);
expand({etf,T},C,P) -> term_to_binary(expand(T,C,P));
expand(X,C,P) when is_tuple(X)->list_to_tuple([expand(Y,C,P)||Y<-tuple_to_list(X)]);
expand([H|T],C,P)->[expand(H,C,P)|expand(T,C,P)];
expand(X,_,_) -> X.

strip({file_descriptor,prim_file,#{owner:=Owner,handle:=H,r_buffer:=B,r_ahead_size:=0}=Data})
    when Owner=:=self(), is_reference(H), is_reference(B), H=/=B, map_size(Data)=:=4 ->
    {file_descriptor,prim_file,owned};
strip({file_descriptor,prim_file,#{owner:=Owner,handle:=H}=Data})
    when Owner=:=self(), is_reference(H), map_size(Data)=:=2 ->
    {file_descriptor,prim_file,owned_write};
strip({continuation,Owner,Position,Pending}) when Owner=:=self() ->
    {continuation,owner,Position,Pending};
strip(X) when is_tuple(X) -> list_to_tuple([strip(Y)||Y<-tuple_to_list(X)]);
strip([H|T]) -> [strip(H)|strip(T)];
strip(X) when is_reference(X);is_map(X);is_pid(X) -> exit(unexpected_resource);
strip(X) -> X.

d(F,A)-> {keep,?D,F,A}.
s(F,A)-> {[2],?D,F,A}.
f(F,A)-> {keep,file,F,A}.
seed(File,Bin)-> f(write_file,[File,Bin]).
read(File)-> f(read_file,[File]).
check(F)-> {keep,check,F,[]}.
header()-> <<1,2,3,4,99,88,77,11>>.
head()-> {ok,<<"head">>}.
open(F,Name,Repair,Mode,Head)-> {[2,2],?D,F,[Name,Repair,Mode,Head]}.
write_log(File,Inputs)-> [d(logl,[Inputs]),s(fwrite,[state,File,{prev,[1]},{prev,[2]}])].
chunk(File,Limit)-> {[1],?D,chunk,[state,File,0,[],Limit]}.
next_chunk(File,Limit)-> {[1],?D,chunk,[state,File,{prev,[2,1,3]},{prev,[2,1,4]},Limit]}.

groups() ->
    [{headers,headers()},{versions,versions()},{internal,internal()},{external,external()},
     {repair,repair()},{chunks,chunks()},{large,large()},{timer,timer()},
     {wrap_int,wrap_int()},{wrap_ext,wrap_ext()},{rotation,rotation()}].

headers() ->
    [d(is_head,[B])||B<-[<<>>,header(),<<1,2,3,4,6,7,8,9>>,<<1,2,3,4,6,7,8,9,10>>,
                         <<0:32,99,88,77,11>>,<<1,2,3,4,0:32>>,bad,<<1:1>>]] ++
    [d(is_quiet,[]),d(set_quiet,[true]),d(is_quiet,[]),d(set_quiet,[42]),
     d(is_quiet,[]),d(set_quiet,[false]),d(is_quiet,[]),d(logl,[[]]),
     d(logl,[[<<>>,<<1,2>>,<<3,4,5>>]]),d(logl,[[1]]),d(logl,[bad]),
     d(logl,[[{repeat,71,65527},{repeat,72,65528}]]),
     d(fwrite,[unused,ignored,<<1>>,0]),d(sync,[wrong,"name"]),d(close,[bad,"name",read_write])].

versions() ->
    Base="counter", Idx=Base++".idx", Siz=Base++".siz",
    [d(read_size_file,[Base]),d(read_size_file_version,[Base]),d(read_index_file,[Base]),d(print_index_file,[Idx])]++
    lists:append([[seed(Siz,Data),d(read_size_file,[Base]),d(read_size_file_version,[Base])]||
      Data<-[<<255:32,3:32>>,<<2,16#100000007:64,4:32>>,<<2,0:32,0:32>>,<<3,9:64,2:32>>,<<>>]])++
    lists:append([[seed(Idx,Data),d(read_index_file,[Base]),d(print_index_file,[Idx])]||
      Data<-[<<2,3:32,5:32,7:32>>,<<0,2:32,3:32,5:32,7:32>>,
             <<0,0:32,2,2:32,3:64,16#100000001:64,7:64>>,<<1,0:31,0:1,1>>,<<0,0:32,3,1:32,2:64>>,
             <<0,65000:32,2:32>>,<<0,0:32,2,0:32,3:64>>,<<0>>,<<>>]])++
    [seed(Idx,<<0,0:32,2,8192:32,0:65528/unit:8,33:64,11:64>>),d(read_index_file,[Base])].

internal() ->
    File="test.log",
    [d(int_open,[File,false,read_only,none]),seed(File,<<>>),d(int_open,[File,false,read_write,none]),
     seed(File,<<"ordinary">>),d(int_open,[File,false,read_only,none]),
     open(int_open,File,truncate,read_write,head()),read(File)] ++
    write_log(File,[<<"abc">>,<<"def">>])++
    [read(File),s(position,[state,File,cur]),read(File),chunk(File,1),next_chunk(File,1),next_chunk(File,5),
     s(sync,[state,File]),s(truncate,[state,File,{ok,<<"replacement">>}]),read(File),
     s(write_cache,[state,File]),read(File),s(truncate_at,[state,File,8]),read(File),
     s(truncate,[state,File,none]),d(close,[state,File,read_write]),read(File),
     open(int_open,File,false,read_write,none),read(File),d(close,[state,File,read_write]),
     open(int_open,File,false,read_only,none),s(position,[state,File,bof]),
     d(chunk_read_only,[state,File,0,[],2]),d(close,[state,File,read_only]),read(File)].

external() ->
    File="external.log",
    [d(ext_open,[File,false,read_only,none]),
     seed("head.bin",<<"ABC">>),open(ext_open,File,false,read_write,{file,read_file,["head.bin"]}),
     s(fwrite,[state,File,<<"DEF">>,3]),read(File),s(sync,[state,File]),read(File),
     s(fwrite,[state,File,[<<"G">>,<<"H">>],2]),d(fclose,[state,File]),read(File),
     open(ext_open,File,true,read_write,head()),s(position,[state,File,eof]),d(fclose,[state,File]),
     open(ext_open,File,false,read_only,none),d(fclose,[state,File]),
     d(ext_open,[File,truncate,read_write,{file,read_file,["missing"]}]),
     d(int_open,[File,truncate,read_write,bad_header]),
     open(int_open,File,truncate,read_write,{file,read_file,["head.bin"]}),
     d(close,[state,File,read_write]),read(File)].

repair() ->
    File="damaged.log", Open= <<1,2,3,4,6,7,8,9>>,
    B=term_to_binary({payload,71}),
    Valid= <<(byte_size(B)):32,98,87,76,65,B/binary>>,
    [d(set_quiet,[true]),
     seed(File,<<Open/binary,Valid/binary,37,38,39,1:32,98,87,76,65,42,Valid/binary,11,12>>),
     d(int_open,[File,false,read_write,none]),open(int_open,File,false,read_only,none),
     d(close,[state,File,read_only]),{[2],?D,int_open,[File,true,read_write,none]},
     read(File),read(File++".TMP"),chunk(File,10),d(close,[state,File,read_write]),read(File),
     seed(File,Open),{[2],?D,int_open,[File,true,read_write,none]},d(close,[state,File,read_write]),read(File)].

chunks() ->
    File="legacy", Head=header(), Valid= <<3:32,12,33,44,55,"old">>,
    [seed(File,<<Head/binary,Valid/binary,2:32,98,87,76,65,"ok">>),
     open(int_open,File,true,read_only,none),
     d(chunk_read_only,[{stored,[2]},File,0,[],1]),
     d(chunk_read_only,[state,File,0,[],2]),d(chunk,[state,File,0,<<1>>,1]),
     d(chunk_read_only,[state,File,0,<<>>,1]),d(close,[state,File,read_only])]++
    lists:append([[seed(File,<<Head/binary,B/binary>>),open(int_open,File,true,read_only,none),
        d(chunk,[state,File,0,[],9]),d(chunk_read_only,[state,File,0,[],9]),
        d(close,[state,File,read_only])]||
        B<-[<<1,2,3>>,<<42,43,Valid/binary>>,<<6:32,98,87,76,65,3,4>>,
            <<10:32,12,33,44,55,1>>,<<65528:32,98,87,76,65,0:128,1,Valid/binary>>]]).

large() ->
    File="large.log",
    [open(int_open,File,truncate,read_write,none)]++
    write_log(File,[<<"small">>,{repeat,17,65528},<<"end">>])++
    [chunk(File,9),next_chunk(File,9),next_chunk(File,9),d(close,[state,File,read_write]),
     open(int_open,File,true,read_only,none),d(chunk_read_only,[state,File,0,[],5]),
     d(chunk_read_only,[state,File,13,[],1]),d(close,[state,File,read_only]),read(File)].

timer() ->
    File="timer.log",
    [open(ext_open,File,truncate,read_write,none),check(dictionary),
     s(fwrite,[state,File,<<>>,0]),check(dictionary),s(fwrite,[state,File,<<1>>,1]),
     check(dictionary),s(fwrite,[state,File,<<2>>,1]),read(File),check(timer),check(dictionary),
     s(write_cache,[state,File]),check(dictionary),read(File),d(fclose,[state,File])].

wrap_int() ->
    File="ring",
    [s(mf_int_open,[File,25,3,truncate,read_write,none,2]),d(get_wrap_size,[state]),
     s(mf_int_log,[state,[<<"abc">>,<<"defg">>,<<"h">>,<<"ijk">>],none]),
     s(mf_write_cache,[state]),s(mf_sync,[state]),read(File++".idx"),read(File++".siz"),
     d(read_index_file,[File]),d(mf_int_chunk_step,[state,0,0]),d(mf_int_chunk_step,[state,{3,1},-1]),
     {[1],?D,mf_int_chunk,[state,0,[],4]},{[1],?D,mf_int_chunk_read_only,[state,{1,0},[],4]},
     s(mf_int_inc,[state,head()]),s(change_size_wrap,[state,{40,1},2]),d(get_wrap_size,[state]),
     s(mf_int_inc,[state,none]),s(mf_int_inc,[state,none]),s(change_size_wrap,[state,{40,4},1]),
     d(mf_int_chunk_step,[state,{1,0},2]),d(mf_int_close,[state,read_write]),read(File++".idx"),
     read(File++".1"),read(File++".siz"),s(mf_int_open,[File,40,4,false,read_only,none,1]),
     d(mf_int_close,[state,read_only]),d(remove_files,[wrap,File,1,4]),read(File++".1")].

wrap_ext() ->
    File="ring",
    [s(mf_ext_open,[File,5,3,truncate,read_write,head(),2]),
     s(mf_ext_log,[state,[<<"12">>,<<"34">>,<<"56789">>],none]),s(mf_sync,[state]),
     s(mf_ext_inc,[state,none]),s(mf_ext_log,[state,[<<"a">>,<<"bc">>],none]),s(mf_write_cache,[state]),
     d(mf_ext_close,[state,read_write]),read(File++".1"),read(File++".2"),read(File++".3"),
     read(File++".idx"),d(read_index_file,[File]),
     seed(File++".idx",<<1,1:32,2:32,3:32>>),s(mf_ext_open,[File,12,2,false,read_write,none,2]),
     d(get_wrap_size,[state]),d(mf_ext_close,[state,read_write]),read(File++".idx"),
     seed(File++".idx",<<0,1:32,1:32,2:32>>),s(mf_ext_open,[File,12,2,false,read_write,none,1]),
     d(mf_ext_close,[state,read_write]),read(File++".idx")].

rotation() ->
    File="rolled.log",
    [seed(File++".0",<<"old">>),seed(File++".3.gz",<<"stale">>),
     s(open_rotate_log_file,[File,{5,3},none]),d(get_rotate_size,[state]),
     read(File++".0.gz"),read(File++".3.gz"),
     s(rotate_ext_log,[state,[<<"abc">>,<<"de">>,<<"fgh">>,<<"ijkl">>],none]),
     s(rotate_write_cache,[state]),s(mf_sync,[state]),read(File),read(File++".0.gz"),read(File++".1.gz"),
     {[],?D,do_rotate,[state,head()]},read(File),read(File++".0.gz"),
     s(change_size_rotate,[state,{10,1}]),read(File++".1.gz"),
     s(change_size_rotate,[state,{10,2}]),d(rotate_ext_close,[state]),
     d(rotate_files,[File,0]),read(File),d(remove_files,[rotate,File,0,3]),read(File++".0.gz"),
     seed(File,{repeat,50,100100}),d(rotate_files,[File,2]),read(File++".0.gz")].
