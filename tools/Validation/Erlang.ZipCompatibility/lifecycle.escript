#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1 -noshell
%% Additional real file, lifecycle and format-boundary observations. Uses
%% zip_contract.etf from capture.escript in a new private working directory.
-mode(compile).
-export([log/2]).
-include_lib("kernel/include/file.hrl").


log(Event,Config) ->
    self() ! {observed,Event,Config},
    ok.

start_capture() ->
    ok=logger:remove_handler(default),
    ok=logger:add_handler(stream,?MODULE,#{config=>#{marker=>here}}).

events() ->
    receive
        {observed,#{level:=Level,msg:=Msg,meta:=Meta}=Event,#{module:=?MODULE}=Config} ->
            3=map_size(Event),
            #{pid:=Pid,gl:=Gl,time:=Time}=Meta,
            Pid=self(), Gl=group_leader(), true=is_integer(Time) andalso Time>0,
            Rest=maps:without([pid,gl,time],Meta),
            Payload=case Rest of
                #{report_cb:=F} ->
                    true=is_function(F,1),
                    {report,Report}=Msg,
                    Rest#{report_cb=>F(Report)};
                _ -> Rest
            end,
            [{Level,Msg,Payload,maps:remove(module,Config)}|events()]
    after 0 -> [] end.

main([]) ->
    {ok,Input}=file:read_file("zip_contract.etf"),
    {_,Sample,Files,_}=binary_to_term(Input),
    {ok,{_,One}}=zip:create("m",[hd(Files)],[memory,{extra,[]}]),
    Groups=[
        {writer,[{F,B} || F<-[zip,create],
            B<-[<<1,2,3>>,binary:copy(<<246>>,32),{"m",binary:copy(<<8>>,48)},bad]]},
        {extras,extras(One)},
        {paths,["../one","./one","a/../../one","../../d/one","a/../one","one/..","/one","file","../dir/"]},
        {lifetime,[normal,failed,missing_crc]},
        {files,[zip,create,cooked,raw,keep_old_files,skip_directories,server,server_get,source,source_cooked,missing_input]},
        {supplementary_windows,[cooked,raw,keep_old_files,skip_directories,server]}
    ],
    Results=[collect(Group,Cases,Sample,Files)||{Group,Cases}<-Groups],
    lists:foreach(fun({Name,Rows})->io:format("~p ~p~n",[Name,length(Rows)]) end,Results),
    io:format("~p additional observations~n",[lists:sum([length(Rows)||{_,Rows}<-Results])]),
    ok=file:write_file("zip_lifecycle.etf",term_to_binary(Results,[{minor_version,2}]),[exclusive]).

collect(paths=Group,Cases,Sample,Files) ->
    ok=start_capture(),
    Result=group(Group,Cases,Sample,Files),
    Report=events(),
    ok=logger:remove_handler(stream),
    io:format("~p path events~n",[length(Report)]),
    ok=file:write_file("zip_path_events.etf",term_to_binary(Report,[deterministic,{minor_version,2}]),[exclusive]),
    Result;
collect(Group,Cases,Sample,Files) ->
    group(Group,Cases,Sample,Files).

group(Group,Cases,Sample,Files) ->
    {Group,[{Key,observe(fun()->probe(Group,Key,Sample,Files) end)}||Key<-Cases]}.

observe(F) ->
    try F() of
        {error,{'EXIT',{Reason,[Frame|_]}}} -> {caught,Reason,Frame};
        Other -> {returned,Other}
    catch Class:Reason -> {raised,Class,Reason}
    end.

probe(writer,{F,B},_,_) -> apply(zip,F,[B,[],[memory]]);
probe(extras,{_,B},_,_) ->
    {observe(fun()->zip:list_dir(B,[{extra,[uid_gid]}]) end),
     observe(fun()->zip:list_dir(B,[{extra,[uid_gid,extended_timestamp]}]) end),
     observe(fun()->zip:unzip(B,[memory,{extra,[uid_gid,extended_timestamp]}]) end)};
probe(paths,Name,_,[{_,Data,Info}|_]) ->
    {ok,{_,B}}=zip:create("path.zip",[{Name,Data,Info}],[memory,{extra,[]}]),
    {zip:list_dir(B,[names_only]),observe(fun()->zip:unzip(B,[memory]) end),
     observe(fun()->zip:unzip(B,[memory,{file_list,[Name]}]) end)};
probe(lifetime,Key,B,_) -> lifetime(Key,B);
probe(files,Key,_,Files) ->
    Name=atom_to_list(Key),
    ok=file:make_dir(Name),
    {ok,{_,Image}}=zip:create("limited.zip",lists:sublist(Files,5),[memory,{extra,[]}]),
    folder(Key,filename:absname(Name),Image,Files);
probe(supplementary_windows,Key,B,Files) ->
    Name="supplementary_"++atom_to_list(Key),
    ok=file:make_dir(Name),
    folder(Key,filename:absname(Name),B,Files).

patch(B,P,Bytes) ->
    N=byte_size(Bytes), <<Head:P/binary,_:N/binary,Tail/binary>>=B,
    <<Head/binary,Bytes/binary,Tail/binary>>.

extra(B,Payload)->
    <<Base:81/binary,End/binary>>=B,
    N=byte_size(Payload),
    <<(patch(Base,64,<<N:16/little>>))/binary,Payload/binary,(patch(End,12,<<(47+N):32/little>>))/binary>>.

tlv(Tag,Value)-> <<Tag:16/little,(byte_size(Value)):16/little,Value/binary>>.

extras(B) ->
    Large=patch(patch(B,54,<<16#ffffffff:32,16#ffffffff:32>>),76,<<16#ffffffff:32>>),
    Unix=fun(Data)->extra(B,tlv(16#7875,Data)) end,
    Time=fun(Data)->extra(B,tlv(16#5455,Data)) end,
    [{custom,extra(B,tlv(77,<<"abc">>))},{truncated,extra(B,<<1,2,3>>)},
     {bad_length,extra(B,<<1,0,3,0,99>>)},
     {large,extra(Large,tlv(1,<<3:64/little,3:64/little,0:64/little>>))},
     {large_short,extra(Large,tlv(1,<<3:64/little,3:64/little>>))},
     {unix,Unix(<<1,2,511:16/little,3,16#abcdef:24/little>>)},
     {unix_large,Unix(<<1,10,16#123456789abcdef12345:80/little,0>>)},
     {unix_empty,Unix(<<1,0,0>>)}, {unix_other,Unix(<<2,0,0>>)},
     {unix_short,Unix(<<1,0>>)}, {unix_bad,Unix(<<>>)},
     {time_empty,Time(<<7>>)}, {time_bad,Time(<<>>)},
     {time_short,Time(<<1,1,2>>)}, {time_overrun,Time(<<0,55>>)}].

lifetime(missing_crc,B)->
    Old=process_flag(trap_exit,true),
    {ok,H}=zip:zip_open(B,[memory]),
    Ref=monitor(process,H),
    H!{self(),{get_crc32,"missing"}},
    Why=receive {'DOWN',Ref,process,H,R}->R end,
    receive {'EXIT',H,Why}->ok end,
    process_flag(trap_exit,Old),
    Why;
lifetime(Key,B)->
    Self=self(),
    {Owner,Monitor}=spawn_monitor(fun()->
        {ok,H}=zip:zip_open(B,[memory]),
        Self!{self(),H},
        receive finish->exit(Key) end
    end),
    Server=receive {Owner,H}->H end,
    Ref=monitor(process,Server),
    Owner!finish,
    receive {'DOWN',Monitor,process,Owner,Key}->ok end,
    receive {'DOWN',Ref,process,Server,Why}->Why end.

folder(Mode,Root,_B,Files) when Mode=:=zip;Mode=:=create ->
    Name=filename:join(Root,"archive.zip"),
    {ok,Name}=apply(zip,Mode,[Name,Files]),
    {ok,Disk}=file:read_file(Name),
    {ok,{Name,Memory}}=apply(zip,Mode,[Name,Files,[memory]]),
    true = Disk =:= Memory,
    {zip:list_dir(Name,[{extra,[uid_gid]}]),zip:unzip(Name,[memory])};
folder(Mode,Root,_B,_Files) when Mode=:=source;Mode=:=source_cooked ->
    Name=filename:join(Root,"from_files.zip"),
    Directory=filename:join(Root,"dir"),
    ok=file:make_dir(Directory),
    A=filename:join(Root,"a.txt"),
    C=filename:join(Directory,"child"),
    ok=file:write_file(A,binary:copy(<<"a">>,17009),[exclusive]),
    ok=file:write_file(C,<<"nested">>,[exclusive]),
    Time={{2024,5,3},{9,8,6}},
    [ok=file:write_file_info(File,#file_info{mtime=Time,atime=Time})||File<-[A,C,Directory]],
    Options=[{cwd,Root},{extra,[]}],
    Opts=case Mode of source->Options;_->[cooked|Options] end,
    {ok,Name}=zip:create(Name,["a.txt","dir"],Opts),
    {ok,Image}=file:read_file(Name),
    {ok,{Name,Image}}=zip:create(Name,["a.txt","dir"],[memory|Opts]),
    {ok,[{"a.txt",Bytes},{"dir/",<<>>},{"dir/child",<<"nested">>}]}=zip:extract(Image,[memory]),
    {zip:table(Image,[names_only]),byte_size(Bytes),erlang:crc32(Bytes)};
folder(missing_input,Root,_,_) ->
    File=filename:join(Root,"absent"),
    {error,{File,{{file,file_info,[File,[{time,posix}]]},enoent}}}=
        zip:create("unused",["absent"],[memory,{cwd,Root}]),
    enoent;
folder(Mode,Root,B,_Files) ->
    Opts=[{cwd,Root}],
    A=filename:join(Root,"a"),
    Result=case Mode of
        server->{ok,H}=zip:zip_open(B,Opts),
            R=zip:zip_get(H),ok=zip:zip_close(H),R;
        server_get->{ok,H}=zip:zip_open(B,Opts),
            {ok,A}=zip:zip_get("a",H),ok=zip:zip_close(H),{ok,[A]};
        keep_old_files->ok=file:write_file(A,<<"keep">>,[exclusive]),zip:extract(B,[keep_old_files|Opts]);
        skip_directories->zip:extract(B,[skip_directories|Opts]);
        cooked->zip:extract(B,[cooked|Opts]);
        raw->zip:unzip(B,Opts)
    end,
    Rel=case Result of
        {ok,Paths}->
            true=lists:all(fun(Path)->lists:prefix(Root++"/",Path) end,Paths),
            [lists:nthtail(length(Root)+1,Name)||Name<-Paths];
        {error,{Bad,{{file,open,[Bad,Modes]},badarg}}}->
            Bad=filename:join(Root,[16#1f331,$.,$x]),
            {error,{filename:basename(Bad),{{file,open,[filename:basename(Bad),Modes]},badarg}}}
    end,
    Snapshot=[{Name,file:read_file(filename:join(Root,Name))}||Name<-["a","empty","dir/"++[16#e9]++".txt","test.zip",[16#1f331,$.,$x]]],
    {Rel,filelib:is_dir(filename:join(Root,"dir")),Snapshot}.
