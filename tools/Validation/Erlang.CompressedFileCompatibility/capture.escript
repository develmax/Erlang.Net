#!/usr/bin/env escript
%%! +S 2:2 +A 2
%% SPDX-License-Identifier: Apache-2.0
-mode(compile).
-define(M,raw_file_io_compressed).
-define(D,raw_file_io_deflate).
-define(I,raw_file_io_inflate).
-define(F,"compressed-\x{3A9}-\x{4E2D}.gz").

main([Target]) ->
    {error,enoent} = file:read_link_info(?F),
    Exports = [{M,lists:sort(M:module_info(exports) -- [{module_info,0},{module_info,1}])} ||
                M <- [?M,?D,?I]],
    Rows = [{Name,run_group(Steps)} || {Name,Steps} <- cases()],
    {error,enoent} = file:read_link_info(?F),
    Bytes = term_to_binary({Exports,Rows},[deterministic]),
    io:format("~p exports ~p groups ~p operations ~p bytes~n",
              [lists:sum([length(E) || {_,E} <- Exports]),length(Rows),
               lists:sum([length(R) || {_,R} <- Rows]),byte_size(Bytes)]),
    ok = file:write_file(Target,Bytes,[exclusive]).

run_group(Steps) ->
    erase(fd),
    {error,enoent} = file:read_link_info(?F),
    Results = [{Op,observe(Op)} || Op <- Steps],
    {error,enoent} = file:read_link_info(?F),
    Results.

cases() ->
    A = <<"one\r\ntwo\nlast">>,
    B = <<0,255,"other\n">>,
    GzA = zlib:gzip(A),
    GzB = zlib:gzip(B),
    Both = <<GzA/binary,GzB/binary>>,
    Write = {open,[raw,binary,write,compressed]},
    Read = {open,[raw,binary,read,compressed]},
    ReadOne = {open,[raw,binary,read,compressed_one]},
    Delay = {delayed_write,128,60000},
    Close = {close,[]},
    Here = {position,[cur]},
    Line = {read_line,[]},
    Start = {position,[bof]},
    Writer = [{write,[[]]},visible,{write,[[<<"one">>,13|<<10>>]]},Here,
              {write,["two\nlast"]},Here,{position,[2]},{position,[{cur,-1}]},
              {position,[{cur,5}]},Here,{position,[eof]},{position,[{eof,-1}]},
              {position,[-1]},{position,[bad]},{position,[{cur,bad}]},
              {write,[[bad]]},{write,[B]},Here,Close,visible,unpack],
    Reader = [{read,[0]},Here,Line,Here,Line,Here,Line,Here,Line,Here,Start,
              {read,[2]},Here,{position,[{cur,2}]},{read,[9]},Here,{read,[1]},
              {position,[2048]},Here,{position,[1]},Here,{read,[999]},Here,
              {position,[-1]},{position,[eof]},{position,[{eof,0}]},
              {position,[{bof,-1}]},{position,[bad]},Here,Close],
    Other = [{sync,[]},{datasync,[]},{truncate,[]},{advise,[0,2,normal]},{allocate,[0,2]},
             {pwrite,[0,<<"data">>]},{pwrite,[[{1,"ok"},skip]]},
             {pwrite,[[{0,[bad]}]]},{pwrite,[0,[bad]]},{pread,[0,2]},{pread,[[{0,1}]]},
             {ipread,[0,256]},{read_info,[]},{internal,[]},{sendfile,[]}],
    Boundary = binary:copy(<<"0123456789abcdef">>,1690),
    Mixed = random(25927,43,<<>>),
    Bad = binary:part(GzA,0,byte_size(GzA)-4),
    Corrupt = <<31,139,8,0,0:48,7,42,2,3>>,
    [
        {missing,[Read,ReadOne,{open,[binary,read,compressed]},
                  {open,[raw,binary,read,write,compressed]},
                  {open,[raw,binary,append,compressed]}]},
        {writer,[Write,{read,[1]},Line] ++ Other ++ Writer ++ [Close,Here,{write,["after"]},delete]},
        {write_server,[{open,[binary,write,compressed]}|Writer -- [{position,[{cur,bad}]}]] ++ [Close,delete]},
        {server_down,[{open,[binary,write,compressed]},{write,[A]},
                      {position,[{cur,bad}]},{write,[B]},Here,Close,
                      {await_gzip,A},visible,unpack,delete]},
        {write_list,[{open,[raw,write,compressed]},{write,["list"]},Close,visible,delete]},
        {empty_writer,[Write,Close,visible,unpack,Read,Here,Line,{read,[0]},Close,delete]},
        {delayed,[{open,[raw,binary,write,Delay,compressed]},
                  {write,["body"]},visible,Here,Close,visible,unpack,delete]},
        {reader,[{seed,GzA},Read,{write,["bad"]}] ++ Other ++ Reader ++ [Close,Here,delete]},
        {read_list,[{seed,GzA},{open,[raw,read,compressed]} |Reader] ++ [delete]},
        {read_server,[{seed,GzA},{open,[binary,read,compressed]} |Reader] ++ [delete]},
        {read_server_list,[{seed,GzA},{open,[read,compressed]},Line,Here,Line,Line,Line,Close,delete]},
        {passthrough,[{seed,A},Read,Line,Here,{pread,[0,3]},{read_info,[]},{position,[eof]},Here,
                      {position,[0]},{read,[99]},Here,{write,["bad"]},Close,delete]},
        {one_plain,[{seed,B},ReadOne,{read,[5]},Here,Start,Line,Close,delete]},
        {empty_plain,[{seed,<<>>},Read,Line,{read,[0]},Here,{read,[1]},Close,delete]},
        {members,[{seed,Both},Read,{read,[999]},Here,{read,[2]},Start,{read,[9]},Here,
                  {read,[999]},Here,Close,ReadOne,{read,[999]},Here,{read,[1]},Start,Line,Close,delete]},
        {short,[{seed,Bad},Read,{read,[100]},Here,Line,Start,Line,Close,delete]},
        {corrupt,[{seed,Corrupt},Read,{read,[1]},Here,Line,Start,Line,Close,delete]},
        {trailing,[{seed,<<GzA/binary,"trailing">>},Read,{read,[20]},Here,Close,
                   ReadOne,{read,[20]},Here,Close,delete]},
        {boundary,[Write,{write,[Boundary]},Here,{position,[{cur,30}]},Here,Close,visible,
                   Read,{read,[8191]},Here,{position,[16385]},Here,{read,[9]},Here,
                   {position,[16384]},Here,{read,[27]},Here,{position,[99999]},Here,Close,delete]},
        {incompressible,[Write,{write,[Mixed]},Here,Close,visible,
                         Read,{read,[1]},{read,[8192]},Here,{position,[19]},Here,
                         {read,[16384]},Here,{position,[28000]},Here,Close,delete]},
        {line_chunks,[{seed,zlib:gzip(<<Boundary/binary,13,10,10,"last">>)},Read,
                      Line,Here,Line,Here,Line,Here,Line,Close,delete]},
        {sizes,[{seed,GzA},Read,{read,[-1]},{read,[bad]},Here,{read,[0]},Here,Close,delete]}
    ].

random(0,_,Acc) -> Acc;
random(N,Seed,Acc) ->
    Next = (Seed*1664525+1013904223) band 16#ffffffff,
    random(N-1,Next,<<Acc/binary,(Next bsr 24)>>).

observe(Op) ->
    try run(Op)
    catch Class:Reason -> {exception,Class,Reason}
    end.

run({open,Modes}) ->
    erase(fd),
    case file:open(?F,Modes) of
        {ok,Fd} -> put(fd,Fd),{ok,descriptor(Fd)};
        Other -> Other
    end;
run({seed,Bytes}) -> file:write_file(?F,Bytes);
run({await_gzip,Bytes}) -> await_gzip(Bytes,200);
run(visible) -> file:read_file(?F);
run(unpack) ->
    {ok,Gzip} = file:read_file(?F),
    zlib:gunzip(Gzip);
run(delete) -> file:delete(?F);
run({read_info,[]}) ->
    case file:read_file_info(get(fd)) of
        {ok,Info} -> {ok,element(2,Info)};
        Error -> Error
    end;
run({ipread,Args}) -> apply(?M,ipread_s32bu_p32bu,[get(fd)|Args]);
run({internal,[]}) -> ?M:internal_get_nif_resource(get(fd));
run({sendfile,[]}) -> ?M:sendfile(get(fd),undefined,0,0,0,[],[],[]);
run({Name,Args}) -> apply(file,Name,[get(fd)|Args]).

descriptor(Fd) when is_pid(Fd) -> process;
descriptor({file_descriptor,raw_file_io_list,Child}) -> {list,descriptor(Child)};
descriptor({file_descriptor,?M,{Owner,Pid}}) -> {raw,Owner=:=self(),is_process_alive(Pid)}.

await_gzip(_,0) -> error(flush_timeout);
await_gzip(Bytes,N) ->
    case file:read_file(?F) of
        {ok,Gzip} ->
            try zlib:gunzip(Gzip) of
                Bytes -> ok;
                _ -> error(unexpected_output)
            catch error:data_error -> receive after 10 -> await_gzip(Bytes,N-1) end
            end;
        _ -> receive after 10 -> await_gzip(Bytes,N-1) end
    end.
