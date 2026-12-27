#!/usr/bin/env escript
%%! +S 1:1 +A 1 +SDcpu 1 +SDio 1
-mode(compile).

%% Requires room for the file and a full binary reply. Retain only sizes,
%% explicit boundary bytes and positions. Release each reply before the next.
main([Directory]) ->
    Version = filename:join([code:root_dir(), "releases", "29", "OTP_VERSION"]),
    {ok, Text} = file:read_file(Version),
    <<"29.2.1">> = string:trim(Text),
    "17.1.4" = erlang:system_info(version),
    N = 1 bsl 28,
    {ok, File} = ram_file:open(<<1,2>>, [read, write, binary]),
    try
        {ok, 0} = ram_file:position(File, 0),
        ok = ram_file:pwrite(File, N - 1, <<3>>),
        {ok, N} = ram_file:get_size(File),
        {ok, 0} = ram_file:position(File, cur),
        Results = lists:map(fun(Operation) ->
            Record = sample(File, Operation, N),
            true = erlang:garbage_collect(),
            io:format("~w~n", [Record]),
            Record
        end, [get_file, pread, read]),
        ok = file:write_file(filename:join(Directory, "large.etf"),
                             term_to_binary(Results), [exclusive]),
        {ok, <<3>>} = ram_file:pread(File, N - 1, N),
        [{get_file, N, 1, 2, 3, 0},
         {pread, N, 1, 2, 3, 0},
         {read, N, 1, 2, 3, N}] = Results,
        eof = ram_file:read(File, 1)
    after
        ok = ram_file:close(File)
    end.

sample(File, Operation, N) ->
    Reply = case Operation of
        get_file -> ram_file:get_file(File);
        pread -> ram_file:pread(File, 0, N);
        read -> ram_file:read(File, N)
    end,
    {ok, Position} = ram_file:position(File, cur),
    case Reply of
        {ok, B} when is_binary(B), byte_size(B) =:= N ->
            {Operation, N, binary:at(B, 0), binary:at(B, 1), binary:at(B, N - 1), Position};
        {ok, B} when is_binary(B) ->
            {Operation, byte_size(B), Position};
        {error, Reason} ->
            {Operation, error, Reason, Position};
        eof ->
            {Operation, eof, Position}
    end.
