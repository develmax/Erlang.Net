#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1 -noshell
%% SPDX-License-Identifier: Apache-2.0
-mode(compile).

-define(LOG,disk_log).
-define(REG,disk_log_server).
-define(NAME,sample).

main([]) ->
    {ok,Version}=file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    "29.2.1"=string:trim(binary_to_list(Version)),
    {ok,[]}=file:list_dir("."),
    {ok,Root}=file:get_cwd(),
    ok=?LOG:start(),
    []=?LOG:all(),
    Groups=[capture(Name,Commands,Root)||{Name,Commands}<-groups()],
    Calls=lists:usort([{M,F,length(A)}||{_,Rows,_}<-Groups,{{M,F,A},_}<-Rows,M=/=check]),
    Exports=lists:sort([{M,F,N}||M<-[?LOG,?REG],{F,N}<-M:module_info(exports),F=/=module_info]),
    Bytes=term_to_binary({Exports,Calls,Groups},[{minor_version,2}]),
    ok=file:write_file("disk_service_contract.etf",Bytes,[exclusive]),
    io:format("~p groups ~p rows ~p direct signatures ~p module exports ~p bytes~n",
              [length(Groups),lists:sum([length(R)||{_,R,_}<-Groups]),length(Calls),length(Exports),byte_size(Bytes)]).

capture(Name,Commands,Root) ->
    Folder=atom_to_list(Name),
    ok=file:make_dir(Folder),
    ok=file:set_cwd(Folder),
    try
        Parent=self(),
        {Pid,Ref}=spawn_monitor(fun()->
            process_flag(trap_exit,true),
            R=[observe(Command)||Command<-Commands],
            []=?LOG:all(),
            Parent!{self(),R}
        end),
        Rows=receive
            {Pid,Results}->Results;
            {'DOWN',Ref,process,Pid,Reason}->exit({Name,Reason})
        after 14000->exit({timeout,Name}) end,
        receive {'DOWN',Ref,process,Pid,normal}->ok after 1000->exit({owner,Name}) end,
        {ok,List}=file:list_dir("."),
        Files=[begin {ok,Bin}=file:read_file(File),{File,Bin} end||File<-lists:sort(List)],
        io:format("~p ~p rows ~p files~n",[Name,length(Rows),length(Files)]),
        {Name,Rows,Files}
    after
        ok=file:set_cwd(Root)
    end.

observe({M,F,A}=Command) ->
    Args=[expand(X)||X<-A],
    try exec(M,F,Args) of
        Result ->
            case Result of
                {ok,_,Log,_} when element(1,Log)=:=log -> put(log,Log);
                {C,_} when element(1,C)=:=continuation -> put(cursor,C);
                {C,_,_} when element(1,C)=:=continuation -> put(cursor,C);
                _->ok
            end,
            {Command,{returned,strip(Result)}}
    catch Class:Reason -> {Command,{Class,strip(Reason)}} end.

exec(check,notes,[]) -> notes([]);
exec(check,state,[]) -> get(log);
exec(check,stop,[]) -> erase(log),ok;
exec(M,F,A) when M=:=?LOG; M=:=?REG; M=:=sys -> apply(M,F,A).

notes(Acc) ->
    receive
        {disk_log,Node,Name,Note} when Node=:=node()->notes([{Name,Note}|Acc]);
        {'EXIT',_,normal}->notes(Acc)
    after 0 -> lists:reverse(Acc) end.

expand(owner) -> self();
expand(server) -> whereis(disk_log_server);
expand(logpid) -> ?REG:get_log_pid(?NAME);
expand(cursor) -> get(cursor);
expand(record) -> get(log);
expand(T) when is_tuple(T)->list_to_tuple([expand(X)||X<-tuple_to_list(T)]);
expand([H|T])->[expand(H)|expand(T)];
expand(X)->X.

strip(Pid) when is_pid(Pid), Pid=:=self() -> owner;
strip(Pid) when is_pid(Pid) ->
    case Pid=:=whereis(disk_log_server) of
        true->server;
        false->true=(Pid=:=?REG:get_log_pid(?NAME)),logpid
    end;
strip({file_descriptor,prim_file,#{owner:=Owner,handle:=H,r_buffer:=B,r_ahead_size:=0}=Data})
    when Owner=:=self(),is_reference(H),is_reference(B),H=/=B,map_size(Data)=:=4 -> descriptor;
strip(T) when is_tuple(T) -> list_to_tuple([strip(X)||X<-tuple_to_list(T)]);
strip([H|T])->[strip(H)|strip(T)];
strip(X) when is_atom(X);is_number(X);is_binary(X);X=:=[] -> X.

d(F,A)->{?LOG,F,A}.
s(F,A)->{?REG,F,A}.
c(F)->{check,F,[]}.
o(Options)->d(open,[[{name,?NAME},{file,"sample"},{quiet,true}|Options]]).
l(F)->d(F,[?NAME]).
l(F,A)->d(F,[?NAME,A]).
l(F,A,B)->d(F,[?NAME,A,B]).
done()->[l(info),c(notes),l(close),d(all,[])].

groups()->
    [{startup,[d(start,[]),s(start,[]),s(start_link,[]),d(all,[]),s(all,[]),s(get_log_pid,[?NAME]),
               s(close,[owner]),s(open,[bad]),s(open,[{error,badarg}]),d(pid2name,[owner]),
               s(init,[unknown]),s(handle_call,[bad,owner,initial]),s(handle_info,[ignored,initial]),
               s(handle_info,[{pending_reply,owner,not_found},{state,[]}]),s(handle_cast,[msg,initial]),
               s(terminate,[normal,initial]),s(code_change,[old,initial,extra]),
               d(system_code_change,[initial,?LOG,old,extra])]},
     {missing,[l(close),l(info),l(log,abc),l(blog,[1,2]),l(log_terms,[a,b]),l(blog_terms,[<<"a">>]),
               l(alog,abc),l(balog,<<"a">>),l(alog_terms,[]),l(balog_terms,[]),l(sync),l(next_file),
               l(inc_wrap_file),l(block),l(block,false),l(unblock),l(change_size,1),l(change_header,{head,ok}),
               l(change_notify,owner,true),l(reopen,"new"),l(reopen,"new",header),l(breopen,"new",<<"a">>),
               l(truncate),l(truncate,head),l(btruncate,<<"a">>),l(chunk,start),l(bchunk,start),l(chunk_step,start,1),
               l(blog,[256]),l(blog_terms,[a]),l(balog_terms,[<<1>>|bad]),l(log_terms,[a|bad]),
               d(do_sync,[bad]),d(do_info,[bad,0]),d(ll_close,[bad])]},
     {invalid,[d(open,[A])||A<-[bad,[],[bad],[{name,0}],[{name,{not_a_file,1}}],
              [{file,<<"bad">>}],[{name,a}|bad],[{linkto,123}],[{name,a},{mode,read_only},{repair,truncate}],
              [{repair,invalid}],[{size,0}],[{size,{-1,1}}],[{size,{1,65000}}],[{size,{1 bsl 64,1}}],
              [{type,invalid}],[{format,bad}],[{notify,1}],[{mode,read}],[{quiet,none}]]]
              ++[o(Opts)||Opts<-[[{size,{1,2}}],[{type,wrap}],[{head_func,{bad,123,[]}}],
                                 [{format,external},{head,[256]}],[{mode,read_only}]]]},
     {errors,[d(format_error,[E])||E<-[{error,{badarg,name}},{error,file,enoent},{here,{error,no_such_log}},
              {size_mismatch,{1,2},{3,4}},{read_only_mode,a},{format_external,b},{blocked_log,c},{full,a},
              {not_blocked,b},{not_owner,b},{not_blocked_by_pid,a},{new_size_too_small,a,135},{halt_log,b},
              {same_file_name,a},{arg_mismatch,head,a,b},{name_already_open,a},{open_read_write,b},{open_read_only,c},
              {not_internal_wrap,b},no_such_log,nonode,nodedown,{corrupt_log_file,"abc"},{need_repair,"abc"},
              {not_a_log_file,"abc"},{invalid_header,{bad,header}},end_of_log,{invalid_index_file,"abc"},
              {no_continuation,none},{file_error,"abc",enoent},{unknown,12}]]},
     {halt,[o([{notify,true},{head,header}]),s(get_log_pid,[?NAME]),d(pid2name,[logpid]),s(all,[]),l(info),
            l(log,hello),l(log_terms,[one,42,{two,<<"test">>}]),l(alog,{post,1}),l(alog_terms,[post,two]),l(sync),
            l(chunk,start,2),d(chunk_info,[cursor]),l(chunk,cursor),l(chunk,cursor),l(bchunk,start,2),l(bchunk,cursor),
            l(chunk_step,start,1),l(next_file),l(inc_wrap_file),l(change_size,2),l(change_size,infinity),
            l(change_size,bad),l(change_header,{head,updated}),l(change_header,{bad,header}),l(change_notify,owner,wrong),
            l(change_notify,logpid,true),l(change_notify,owner,false),l(change_notify,owner,true),
            l(truncate),l(chunk,start),l(truncate,another),l(chunk,start),l(reopen,"sample"),l(reopen,"previous",fresh),
            l(chunk,start),l(reopen,"another"),l(chunk,start)]++done()},
     {external,[o([{format,external},{notify,true},{head,"Header"}]),l(log,foo),l(alog,bar),l(blog,[1,<<2>>]),
              l(blog_terms,[<<"A">>,"B",["C",<<4>>]]),l(balog,<<"D">>),l(balog_terms,["E","F"]),l(sync),
              l(chunk,start),l(bchunk,start),l(change_header,{head,[256]}),l(btruncate,["Y",<<"Z">>]),
              l(breopen,"previous",<<"new">>),l(blog,<<"!">>),l(sync)]++done()},
     {limit,[o([{size,31},{notify,true}]),l(log_terms,[1,2,3,4]),l(info),l(log,5),l(alog,6),l(info),c(notes),
             l(change_size,64),l(log,7),l(sync),l(chunk,start),l(change_size,infinity),l(log,8)]++done()},
     {locking,[o([{notify,true}]),l(unblock),l(block,false),l(block),l(log,ignored),l(alog,post),l(info),c(notes),
               l(chunk,start),l(sync),l(change_size,1),l(reopen,"unused"),l(truncate),l(unblock),l(block),l(alog,queued),
               l(info),l(chunk,start),l(unblock),l(sync),l(chunk,start)]++done()},
     {owners,[o([{notify,true}]),o([{notify,true}]),o([{notify,false}]),o([{format,external}]),o([{repair,false}]),
              o([{mode,read_only}]),o([{type,wrap},{size,{30,2}}]),o([{head,hello}]),o([{file,"other"}]),
              o([{linkto,none}]),o([{linkto,none}]),l(info),l(close),l(info),l(close)]++done()},
     {readonly,[o([]),l(log_terms,[a,b,c]),l(close),o([{mode,read_only},{notify,true}]),l(log,blocked),l(alog,blocked),
                l(sync),l(chunk,start),l(block),l(change_size,100),l(change_header,{head,b}),
                l(unblock),l(next_file),l(reopen,"unused"),l(truncate),l(change_notify,owner,false),o([{mode,read_write}])]
                ++done()},
     {wrap,[o([{type,wrap},{size,{42,3}},{head,h},{notify,true}]),l(log_terms,[a,b,c,d,e,f]),l(sync),
            l(next_file),l(inc_wrap_file),l(log,g),l(info),l(info),l(chunk,start),l(chunk_step,start,1),l(chunk,cursor),
            l(change_size,{55,2}),l(truncate),l(log,x),l(sync),l(chunk,start),l(reopen,"previous"),l(log,z)]++done()},
     {wrap_external,[o([{format,external},{type,wrap},{size,{5,3}},{head,"H"},{notify,true}]),
                  l(blog_terms,["abc","def","g"]),l(sync),l(inc_wrap_file),l(next_file),l(chunk,start),l(info),
                  l(change_size,{7,2}),l(truncate),l(blog,"done")]++done()},
     {rotate,[o([{format,external},{type,rotate},{size,{8,3}}]),l(blog_terms,["1234","56789"]),l(sync),
              l(next_file),l(inc_wrap_file),l(info),l(change_size,{9,2}),l(truncate),l(blog,"end")]++done()},
     {files,[d(ll_open,[[{name,raw},{file,"sample"},{size,128},{head,head}]]),c(state),
            d(do_info,[record,1]),d(do_log,[record,[term_to_binary(a),term_to_binary(42)]]),
            c(state),d(do_sync,[record]),c(state),d(do_info,[record,3]),d(ll_close,[record]),c(stop)]}].
