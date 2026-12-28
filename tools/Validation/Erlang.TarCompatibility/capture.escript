#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1 -noshell
%% Trusted OTP 29.2.1 reference. All file operations use the fresh private root.
-mode(compile).
-include_lib("kernel/include/file.hrl").

main([]) ->
    "29" = erlang:system_info(otp_release),
    {ok,V} = file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    "29.2.1" = string:trim(binary_to_list(V)),
    Exports = lists:sort(erl_tar:module_info(exports) -- [{module_info,0},{module_info,1}]),
    Path = "erl_tar-contract",
    ok = file:make_dir(Path),
    {ok,Original} = file:get_cwd(),
    ok = file:set_cwd(Path),
    Files = [{"a",<<"abc">>},{"empty",<<>>},{"dir/"++[16#e9,16#1f331],<<0,1,2,3>>}],
    ok = erl_tar:create("sample.tar",Files,metadata()),
    {ok,Sample} = file:read_file("sample.tar"),
    ok = file:delete("sample.tar"),
    Gzip = zlib:gzip(Sample),
    Cases = [
        {interface,interface()},
        {messages,messages()},
        {reading,reading(Sample,Gzip)},
        {blocks,blocks()},
        {extended,extended()},
        {sparse,sparse()},
        {writer,writer()},
        {callback,callback()},
        {disk,disk()},
        {paths,paths()},
        {device,[silent,t,tt,extract,add,denied,down]}
    ],
    Data = {Sample,Gzip,Files,metadata()},
    Results = [{K,[{C,observe(fun()->probe(K,C,Data) end)}||C<-Commands]}||{K,Commands}<-Cases],
    lists:foreach(fun({K,V0})->io:format("~p ~p~n",[K,length(V0)]) end,Results),
    io:format("total ~p~n",[lists:sum([length(Items)||{_,Items}<-Results])]),
    {ok,[]} = file:list_dir("."),
    ok = file:set_cwd(Original),
    ok = file:del_dir(Path),
    ok = file:write_file("tar_contract.etf",term_to_binary({Exports,Data,Results},[{minor_version,2}])),
    MapInputs = [{Request,maps:keys(Map),Response} ||
                   {_,Rows} <- Results,
                   {Request={format_error,[Map]},Response} <- Rows, is_map(Map)],
    [_] = MapInputs,
    ok = file:write_file("tar_map_contract.etf",term_to_binary(MapInputs,[{minor_version,2}]),[exclusive]).

metadata() ->
    [{atime,1700000000},{mtime,1700000002},{ctime,1700000004},
     {mode,8#100644},{uid,1001},{gid,2002}].

observe(Work) ->
    try Work() of
        Result -> {returned,Result}
    catch
        error:function_clause:Stack ->
            case Stack of
                [{erl_tar,F,A,L}|_] -> {raised,error,function_clause,{F,A,L}};
                _ -> {raised,error,function_clause}
            end;
        Class:Reason -> {raised,Class,Reason}
    end.

probe(writer,Key,_) -> write_probe(Key);
probe(callback,Key,{Sample,_,_,_}) -> callback_probe(Key,Sample);
probe(disk,Key,Data) -> disk_probe(Key,Data);
probe(paths,Key,_) -> path_probe(Key);
probe(device,Key,{Sample,_,_,_}) -> device(Key,Sample);
probe(_, {Function,Args},{Sample,Gzip,_,_}) ->
    Actual = [case A of sample->{binary,Sample}; gzip->{binary,Gzip}; _->A end||A<-Args],
    apply(erl_tar,Function,Actual).

interface() ->
    [{init,[handle,read,bad]},{close,[bad]},{close,[{reader,none,bad,0,none}]},
     {open,[bad,[]]},{open,[{binary,1},[read]]},{open,[{binary,<<>>},read]},
     {open,[{binary,<<>>},[write]]},{open,[{binary,<<>>},[]]},
     {open,[{file,bad},[read,cooked]]},{open,[{file,bad},[read,compressed]]},
     {open,[{file,bad},[read,compressed,cooked]]},{open,[{file,bad},[write]]},
     {open,["missing.tar",[read]]},{open,["missing.tar",[read,read]]},
     {open,["missing.tar",[write,read]]},{open,["missing.tar",[raw,read]]},
     {open,["missing.tar",[bad]]},{open,["missing.tar",[read|bad]]},
     {create,[bad,[]]},{create,[bad,[],[]]},{add,[bad,"x",[]]},
     {add,[bad,{"x",<<>>},[]]},{add,[bad,{1,1},[]]},{add,[bad,<<"x">>,[]]},
     {add,[bad,<<"x">>,"n",[]]},{add,[bad,<<"x">>,bad,[]]},{add,[bad,"x",bad,bad]},
     {add,[{reader,dummy,read,0,none},"a",[]]},
     {extract,[bad]},{extract,["missing.tar",bad]},{extract,[sample,bad]},
     {extract,[{binary,bad},[memory]]},{table,[bad]},{table,[bad,bad]},
     {table,["missing.tar"]},{table,[{reader,dummy,write,0,none}]},
     {extract,[{reader,dummy,bad,0,none},[memory]]},{t,[bad]},{tt,["missing.tar"]}].

messages() ->
    [{format_error,[X]}||X<-[invalid_tar_checksum,bad_header,{bad_header,invalid_string},
        {bad_header,{weird,<<226,146,179>>}},{invalid_header,negative_size},
        invalid_sparse_header_size,invalid_sparse_map_entry,
        {invalid_sparse_map_entry,offset_too_large},invalid_end_of_archive,eof,
        integer_overflow,{misaligned_read,513},invalid_gnu_1_0_sparsemap,
        {invalid_gnu_0_1_sparsemap,"0.1"},unsafe_path,too_big,eacces,enoent,unknown,
        {entry,bad_header},{"x",{"entry",eof}},{<<195,169>>,too_big},
        42,[16#1f331],<<1,2,3>>,{a,b,c},#{a=>1,b=>2}]].

reading(Sample,Gzip) ->
    Size=byte_size(Sample),
    [{table,[sample]},{table,[sample,[]]},{table,[sample,[verbose]]},
     {table,[sample,[verbose,compressed,cooked,ignored]]},{table,[gzip,[compressed]]},
     {table,[sample,[{max_size,0},{files,[]}]]},
     {table,[{binary,<<Gzip/binary,Gzip/binary>>},[compressed]]},
     {extract,[{binary,<<0:4096>>}]},{extract,[sample,[memory]]},
     {extract,[sample,[memory,unknown,keep_old_files,{cwd,"."},{chunks,1}]]},
     {extract,[sample,[memory,{files,["empty","a","a"]}]]},
     {extract,[sample,[memory,{files,[]}]]},{extract,[sample,[memory,{files,["dir/"++[16#e9,16#1f331]]}]]},
     {extract,[sample,[memory,{files,["a"]},{max_size,3}]]},
     {extract,[gzip,[memory,compressed]]},{extract,[sample,[memory,compressed,{max_size,7}]]}]++
    [{extract,[sample,[memory,{max_size,N}]]}||N<-[-1,0,2,3,6,7,8,infinity]]++
    [{extract,[gzip,[memory,compressed,{max_size,N}]]}||N<-[0,7,Size-1,Size,Size+1]].

patch(Block,Offset,Bytes) ->
    Size=byte_size(Bytes),
    <<Prefix:Offset/binary,_:Size/binary,Rest/binary>>=Block,
    <<Prefix/binary,Bytes/binary,Rest/binary>>.

number(X,N) ->
    Octal=integer_to_binary(X,8),
    Z=binary:copy(<<"0">>,N-byte_size(Octal)-1),
    <<Z/binary,Octal/binary,0>>.

checksum(Block,Signed) ->
    Without=patch(Block,148,<<"        ">>),
    Sum=lists:sum([if Signed andalso V>=128 -> V-256;true -> V end || <<V>> <= Without]),
    patch(Without,148,number(Sum,8)).

header(Name,Type,Size,Changes) ->
    Fields=[{0,Name},{100,number(8#100755,8)},{108,number(45,8)},{116,number(78,8)},
            {124,number(Size,12)},{136,number(1700000100,12)},{156,<<Type>>},
            {257,<<"ustar",0,"00">>}|Changes],
    checksum(lists:foldl(fun({P,V},Acc)->patch(Acc,P,V) end,<<0:4096>>,Fields),false).

member(Name,Type,Data,Changes) ->
    H=header(Name,Type,byte_size(Data),Changes),
    N=(512-(byte_size(Data) rem 512)) rem 512,
    <<H/binary,Data/binary,0:N/unit:8>>.

archive(Record) -> {binary,<<Record/binary,0:8192>>}.

list_cases(Archives) -> [{table,[X,[verbose]]}||X<-Archives].
read_cases(Archives) -> [{extract,[X,[memory]]}||X<-Archives].

blocks() ->
    H=header(<<"win\\path">>,$0,0,[]),
    Truncated=header(<<"a">>,$0,5,[]),
    Both=[{binary,X}||X<-[<<>>,<<1>>,<<0:4088>>,<<0:4096>>,<<0:8192>>,<<0:4096,1>>,
                            <<0:4096,H/binary>>,H,<<H/binary,0:4096>>,
                            <<H/binary,0:4096,1>>,<<Truncated/binary>>,
                            patch(H,148,<<"9999999",0>>),patch(H,4,<<88>>),
                            checksum(patch(H,0,<<255>>),false),
                            checksum(patch(H,0,<<16#f0,16#9f,0>>),false)]],
    Types=[archive(member(<<"test">>,T,<<>>,[{157,<<"linked">>}]))||T<-[0,$0,$1,$2,$3,$4,$5,$6,$7,$g,$Q]],
    More=[archive(header(<<"a">>,$0,0,Change)) || Change<-[
             [{257,<<0:64>>}],[{257,<<"ustar  ",0>>}],[{345,<<"dir">>}],
             [{345,<<"star">>},{476,number(111,12)},{488,number(222,12)},{508,<<"tar",0>>}],
             [{108,<<128,0:48,1>>}],[{108,<<255,0:48,1>>}],
             [{108,<<" 1 ",0,"2 3",0>>}],[{136,<<128,0:80,1>>}],[{136,<<255:96>>}],
             [{108,<<"7x",0>>}],[{297,<<255,0>>}]]],
    Unicode=archive(checksum(header(<<195,169>>,$0,0,[]),true)),
    list_cases(Both++Types++More++[Unicode])++read_cases(Both++Types).

extended() ->
    Data=member(<<"short">>,$0,<<"abcd">>,[]),
    Valid=[archive(<<Extra/binary,Data/binary>>)||Extra<-[
        member(<<"pax">>,$x,<<>>,[]),
        member(<<"x">>,$x,<<"9 path=pax-name",10,"9 uid=888",10,"8 gid=91",10,"8 unused=z",10>>,[]),
        member(<<"x">>,$x,<<"9 path=old",10,"9 path=last=value",10,"9 size=2",10>>,[]),
        member(<<"x">>,$x,<<"9 mtime=1700000555.789",10,"9 atime=7",10,"9 ctime=1.23456789091",10>>,[]),
        member(<<"x">>,$x,<<"9 path=./utf8/",16#e2,16#98,16#83,10>>,[]),
        member(<<"k">>,$K,<<"target",0>>,[]),
        member(<<"l">>,$L,<<"very-long/",(binary:copy(<<"n">>,114))/binary,0>>,[]),
        <<(member(<<"l">>,$L,<<"gnu-name",0>>,[]))/binary,
          (member(<<"x">>,$x,<<"9 uid=555",10,"9 path=changed",10>>,[]))/binary>>]],
    Invalid=[archive(<<(member(<<"pax">>,$x,Record,[]))/binary,Data/binary>>)||Record<-[
        <<"a">>,<<"record",10>>,<<"9 no-value",10>>,<<"9 =empty",10>>,<<"9 key=",10>>,
        <<"9 mtime=oops",10>>,<<"9 uid=not-int",10>>]],
    list_cases(Valid++Invalid)++read_cases(Valid++Invalid).

extent(Offset,Length) -> <<(number(Offset,12))/binary,(number(Length,12))/binary>>.

sparse() ->
    Base = [{257,<<"ustar  ",0>>},{483,number(14,12)}],
    Entries = [extent(2,4),<<(extent(1,2))/binary,(extent(8,2))/binary>>,
       <<(extent(0,0))/binary,(extent(10,4))/binary>>,
       <<(extent(4,2))/binary,(extent(1,2))/binary>>,extent(12,4),extent(0,0)],
    Plain = [archive(member(<<"sparse">>,$S,case E==extent(0,0) of true-><<>>;false-><<"abcd">> end,
                         [{386,E}|Base]))||E<-Entries],
    S0=header(<<"long-map">>,$S,4,[{386,extent(8,2)},{482,<<1>>}|Base]),
    S1=patch(<<0:4096>>,0,extent(1,2)),
    Linked=archive(<<S0/binary,S1/binary,"abcd",0:508/unit:8>>),
    All=[Linked,archive(S0)|Plain],
    list_cases(All)++read_cases(All)++
        [{extract,[Linked,[memory,{max_size,N}]]}||N<-[13,14]].

writer() ->
    Simple=[{"file",<<"abc">>},{"empty",<<>>},{[16#1f331,$.,$x],<<255,0>>},
            {lists:duplicate(99,$a),<<1>>},{lists:duplicate(100,$a),<<2>>},{lists:duplicate(101,$a),<<3>>},
            {lists:duplicate(120,$d)++"/name",<<"split">>},
            {lists:duplicate(155,$d)++"/name",<<"full">>},
            {lists:duplicate(156,$d)++"/name",<<"pax">>},
            {"dir/"++lists:duplicate(100,$e),<<"tail">>},
            {"path/"++lists:duplicate(11,16#e9),<<0:4096>>}],
    [{pair,Name,Bin,[]}||{Name,Bin}<-Simple]++
    [{four,"data",binary:copy(<<17>>,Size),[]}||Size<-[1,511,512,513]]++
    [{pair,"meta",<<"z">>,Opts}||Opts<-[
        [{uid,8#7777777},{gid,8#10000000}],[{uid,1000000000},{gid,1000000001}],
        [{uid,99},{uid,12},{gid,456},{mode,8#711},{mtime,0}],
        [{mode,8#10000000}],[{mtime,8#100000000000}],
        [{uid,-1},{gid,-2}],[{uid,9223372036854775807}]]].

write_probe({Form,Name,Bin,Extra}) ->
    start_device(normal,<<>>),
    {ok,R}=erl_tar:init(handle,write,fun operation/2),
    Opts=metadata()++Extra,
    Result=observe(fun()->case Form of
        pair -> erl_tar:add(R,{Name,Bin},Opts);
        four -> erl_tar:add(R,Bin,Name,Opts)
    end end),
    Closed=observe(fun()->erl_tar:close(R) end),
    {Result,Closed,trace()}.

callback() -> [open_binary,open_cooked,read,list_read,seek_fail,read_fail,write_fail,body_fail,
               init_fail,close_fail,misaligned,borrowed,writer_position].

start_device(Kind,Input) ->
    put(kind,Kind),put(bytes,Input),put(offset,0),put(writes,0),put(commands,[]).

trace() -> lists:reverse(get(commands)).

record(Op,Data) -> put(commands,[{Op,Data}|get(commands)]).

operation(close,handle) ->
    record(close,handle),
    case get(kind) of close_fail -> {error,eio}; _ -> ok end;
operation(position,{handle,Request}) ->
    record(position,Request),
    case {get(kind),Request} of
        {init_fail,_} -> {error,einval};
        {seek_fail,N} when is_integer(N) -> {error,eio};
        {misaligned,{cur,0}} ->
            P=get(offset), {ok,if P>=512->P+1;true->P end};
        {_,{cur,0}} -> {ok,get(offset)};
        {_,N} when is_integer(N) -> put(offset,N),{ok,N}
    end;
operation(read2,{handle,Length}) ->
    record(read2,Length),
    Bin=get(bytes), Offset=get(offset),
    case get(kind) of
        read_fail -> {error,eio};
        _ when Offset>=byte_size(Bin), Length>0 -> eof;
        Kind ->
            N=erlang:min(Length,byte_size(Bin)-Offset),
            Read=binary:part(Bin,Offset,N),put(offset,Offset+N),
            {ok,case Kind of list_read->binary_to_list(Read);_->Read end}
    end;
operation(write,{handle,Data}) ->
    record(write,Data), Count=get(writes)+1, put(writes,Count),
    case {get(kind),Count} of
        {write_fail,_} -> {error,eio};
        {body_fail,2} -> {error,enospc};
        _ -> put(offset,get(offset)+iolist_size(Data)),ok
    end.

reader_info({reader,{file_descriptor,Module,_},Mode,Pos,Fun}) ->
    {reader,Module,Mode,Pos,[erlang:fun_info(Fun,K)||K<-[module,name,arity,index,env]]}.

callback_probe(Kind,Sample) when Kind==open_binary; Kind==open_cooked ->
    Opts=case Kind of open_binary->[read];open_cooked->[read,cooked,compressed] end,
    {ok,R}=erl_tar:open({binary,Sample},Opts),
    Data=reader_info(R),
    {Data,erl_tar:table(R),erl_tar:close(R)};
callback_probe(borrowed,Sample) ->
    {ok,Fd}=file:open(Sample,[ram,read,binary]),
    {ok,R}=erl_tar:open({file,Fd},[read]),
    Info=reader_info(R),
    {Info,erl_tar:extract(R,[memory]),file:position(Fd,{cur,0}),erl_tar:close(R)};
callback_probe(Kind,Sample) ->
    start_device(Kind,Sample),
    Mode=case lists:member(Kind,[write_fail,body_fail,writer_position]) of true->write;false->read end,
    case Kind of writer_position->put(offset,127);misaligned->put(offset,3);_->ok end,
    Result=observe(fun()->
        {ok,R}=erl_tar:init(handle,Mode,fun operation/2),
        {reader,handle,Mode,Offset,_}=R,
        Value=observe(fun()->case Kind of
            read -> erl_tar:extract(R,[memory]);
            list_read -> erl_tar:extract(R,[memory]);
            write_fail -> erl_tar:add(R,{"a",<<"x">>},metadata());
            body_fail -> erl_tar:add(R,{"a",<<"x">>},metadata());
            writer_position -> erl_tar:table(R);
            _ -> erl_tar:table(R,[verbose])
        end end),
        {Mode,Offset,Value,observe(fun()->erl_tar:close(R) end)}
    end),
    {Result,trace()}.

disk() ->
    [{create,Opts}||Opts<-[[],[cooked],[compressed],[cooked,compressed]]]++
    [{source,Opts}||Opts<-[[],[cooked],[{chunks,1}],[{chunks,127},dereference]]]++
    [empty,missing,fd,empty_dir,folder].

disk_probe({create,Opts},{_,_,Files,Metadata}) ->
    Path="output.tar",
    try
        Made=erl_tar:create(Path,Files,Metadata++Opts),
        {ok,Written}=file:read_file(Path),
        Body=case lists:member(compressed,Opts) of true -> zlib:gunzip(Written);false -> Written end,
        {Made,Body,erl_tar:table(Path,[verbose|Opts]),erl_tar:extract(Path,[memory|Opts])}
    after file:delete(Path) end;
disk_probe({source,Opts},_) ->
    Path="output.tar",Source="input.txt",
    ok=file:write_file(Source,<<"unique payload">>),
    try
        {ok,R}=erl_tar:open(Path,[write|lists:filter(fun(X)->X==cooked end,Opts)]),
        Added=erl_tar:add(R,"input.txt","nested/renamed.txt",metadata()++Opts),
        Closed=erl_tar:close(R),
        {ok,Bytes}=file:read_file(Path),
        {Added,Closed,Bytes,erl_tar:table(Path,[verbose]),erl_tar:extract(Path,[memory])}
    after file:delete(Source),file:delete(Path) end;
disk_probe(fd,{Sample,_,_,_}) ->
    Path="input.tar",ok=file:write_file(Path,Sample),
    try
        {ok,Fd}=file:open(Path,[read,raw,binary]),
        T=erl_tar:table({file,Fd}),
        {T,file:read(Fd,1)}
    after file:delete(Path) end;
disk_probe(Kind,_) when Kind==empty_dir; Kind==folder ->
    Path="output.tar",Dir="source",Child="source/child.txt",
    ok=file:make_dir(Dir),
    case Kind of folder->ok=file:write_file(Child,<<"hello">>);_->ok end,
    try
        {ok,R}=erl_tar:open(Path,[write]),
        Added=erl_tar:add(R,{"prefix",Dir}, metadata()),
        Closed=erl_tar:close(R),
        {ok,Written}=file:read_file(Path),
        {Added,Closed,Written,erl_tar:table(Path,[verbose]),erl_tar:extract(Path,[memory])}
    after file:delete(Child),file:del_dir(Dir),file:delete(Path) end;
disk_probe(Kind,_) ->
    Path="output.tar",
    try
        Result=case Kind of
            empty -> erl_tar:create(Path,[]);
            missing -> erl_tar:create(Path,[{"stored","missing.txt"}],metadata())
        end,
        {ok,Bytes}=file:read_file(Path),
        {Result,Bytes}
    after file:delete(Path) end.

%% Traversal names deliberately address only siblings inside this test's new
%% private directory. No host absolute name or third-party archive is extracted.
paths() ->
    [{archive(member(<<"d/file">>,$0,<<"new data">>,[])),Opts}||
       Opts<-[[],[{chunks,1}],[{chunks,3}],[keep_old_files],[{files,[]}],[{max_size,7}],[{max_size,8}]]]++
    [{archive(member(Name,T,Data,Extra)),[]}||{Name,T,Data,Extra}<-[
        {<<"../blocked">>,$0,<<"no">>,[]},{<<"..\\blocked">>,$0,<<"no">>,[]},
        {<<"d/../../blocked">>,$0,<<"no">>,[]},
        {<<"d/file">>,$2,<<>>,[{157,<<"../../blocked">>}]},
        {<<"d/file">>,$1,<<>>,[{157,<<"ignored">>}]},
        {<<"d/file">>,$6,<<>>,[]},{<<"d/file">>,$Q,<<"unused">>,[]},
        {<<"d/">>,$5,<<>>,[]},{<<"d/file">>,$0,<<>>,[]},
        {<<"d/",16#e2,16#98,16#83>>,$0,<<"unicode">>,[]}]].

path_probe({Archive,Opts}) ->
    Root="target",Dir="target/d",Path="target/d/file",Unicode="target/d/"++[16#2603],
    ok=file:make_dir(Root),
    try
        case lists:member(keep_old_files,Opts) of
            true -> ok=file:make_dir(Dir),ok=file:write_file(Path,<<"prior">>);
            false -> ok
        end,
        Result=observe(fun()->erl_tar:extract(Archive,[{cwd,Root}|Opts]) end),
        {error,enoent}=file:read_link_info("blocked"),
        Info=case file:read_file_info(Path,[{time,posix}]) of
            {ok,#file_info{type=T,size=Size,mtime=Time}}->{T,Size,Time};
            Error->Error
        end,
        {Result,filelib:is_dir(Dir),file:read_file(Path),file:read_file(Unicode),Info}
    after file:delete(Path),file:delete(Unicode),file:del_dir(Dir),file:del_dir(Root) end.

device(Kind,Sample) ->
    Path="device.tar",
    case Kind of
        tt ->
            %% Choose the same local display time in each host time zone.
            [UTC]=calendar:local_time_to_universal_time_dst({{2024,5,3},{9,8,6}}),
            Epoch=calendar:datetime_to_gregorian_seconds({{1970,1,1},{0,0,0}}),
            Stamp=calendar:datetime_to_gregorian_seconds(UTC)-Epoch,
            ok=erl_tar:create(Path,[{"display",<<"abc">>}],metadata()++[{mtime,Stamp}]);
        _ -> ok=file:write_file(Path,Sample)
    end,
    Parent=self(),Old=group_leader(),
    Device=spawn(fun()->leader(Parent,Kind,[]) end),
    true=group_leader(Device,self()),
    Answer=try observe(fun()->case Kind of
        silent -> erl_tar:table(Path);
        tt -> erl_tar:tt(Path);
        extract -> erl_tar:extract(Path,[memory,verbose]);
        add -> erl_tar:create(Path,[{"file",<<"a">>}],[verbose|metadata()]);
        _ -> erl_tar:t(Path)
    end end)
    after true=group_leader(Old,self()),file:delete(Path) end,
    Device!finish,
    receive {requests,Commands}->{Answer,Commands} after 5000->error(io_timeout) end.

leader(Parent,Kind,Requests) ->
    receive
        {io_request,F,Tag,R} when Kind=/=down ->
            Reply=case Kind of denied->{error,einval};_->ok end,
            F!{io_reply,Tag,Reply},leader(Parent,Kind,[R|Requests]);
        {io_request,_,_,R} -> Parent!{requests,lists:reverse([R|Requests])};
        finish -> Parent!{requests,lists:reverse(Requests)}
    end.
