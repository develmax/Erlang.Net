#!/usr/bin/env escript
%%! +S 1:1 +A 1 +SDcpu 1 +SDio 1
-mode(compile).
main([Dir]) ->
    {ok,Version} = file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(Version),
    "17.1.4" = erlang:system_info(version),
    N = 1 bsl 28,
    {ok,F} = ram_file:open(<<1,2>>,[read,write,binary]),
    try
        {ok,1} = ram_file:position(F,1),
        {ok,<<2>>=Tail} = ram_file:pread(F,1,N),
        {ok,A} = ram_file:position(F,cur),
        {ok,<<2>>} = ram_file:read(F,N),
        {ok,B} = ram_file:position(F,cur),
        {ok,Large} = ram_file:position(F,N),
        End = ram_file:read(F,N),
        {ok,C} = ram_file:position(F,cur),
        {error,Bad} = ram_file:pread(F,0,1 bsl 31),
        {ok,D} = ram_file:position(F,cur),
        {ok,E} = ram_file:position(F,0),
        ok = ram_file:pwrite(F,8,<<3>>),
        {ok,Size} = ram_file:get_size(F),
        {ok,G} = ram_file:position(F,cur),
        {ok,<<3>>=Last} = ram_file:pread(F,8,N),
        {ok,<<1,2>>} = ram_file:read(F,2),
        {ok,H} = ram_file:position(F,cur),
        {ok,All} = ram_file:get_file(F),
        {ok,I} = ram_file:position(F,cur),
        Result = {N,byte_size(Tail),A,B,Large,End,C,Bad,D,E,Size,G,byte_size(Last),H,byte_size(All),I},
        {N,1,1,2,N,eof,N,einval,N,0,9,0,1,2,9,2} = Result,
        ok = file:write_file(filename:join(Dir,"bounds.etf"),term_to_binary(Result),[exclusive]),
        io:format("OTP 29.2.1 ERTS 17.1.4. Clipped read/pread, sparse tail and cursor checks passed ~w~n",[Result])
    after
        ok = ram_file:close(F)
    end.
