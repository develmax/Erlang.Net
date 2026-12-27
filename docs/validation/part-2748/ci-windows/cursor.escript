#!/usr/bin/env escript
%%! +S 1:1 +A 1 +SDcpu 1 +SDio 1
-mode(compile).

%% Run in an empty directory. The short read after pwrite also checks
%% that the reported file position governs subsequent sequential I/O.
main([Dir]) ->
    {ok,Version} = file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    <<"29.2.1">> = string:trim(Version),
    "17.1.4" = erlang:system_info(version),
    lists:foreach(fun(Layer) ->
        {ReadAt,EndAt,WriteAt,Next} = case {Layer,os:type()} of
            {raw,{win32,_}} -> {1,1,2,{ok,<<255>>}};
            {raw,{unix,_}} -> {3,3,3,eof};
            {server,_} -> {1,8,2,{ok,<<255>>}}
        end,
        Path = filename:join(Dir,atom_to_list(Layer) ++ "-cursor.bin"),
        ok = file:write_file(Path,<<0,7,255>>,[exclusive]),
        Modes = case Layer of
            raw -> [read,write,raw,binary];
            server -> [read,write,binary]
        end,
        {ok,File} = file:open(Path,Modes),
        try
            {ok,<<0,7>>} = file:read(File,2),
            {ok,<<255>>} = file:read(File,1),
            {ok,3} = cur(File),
            {ok,<<0>>} = file:pread(File,0,1),
            {ok,ReadAt} = cur(File),
            eof = file:pread(File,8,1),
            {ok,EndAt} = cur(File),
            ok = file:pwrite(File,1,<<8>>),
            {ok,WriteAt} = cur(File),
            Next = file:read(File,1),
            {ok,3} = cur(File),
            {ok,<<>>} = file:read(File,0),
            {ok,3} = cur(File),
            {Zero,AtOne,AtEight,Edge} = case Layer of
                raw -> {eof,3,3,eof};
                server -> {{ok,<<>>},1,8,<<>>}
            end,
            Zero = file:pread(File,1,0),
            {ok,AtOne} = cur(File),
            Zero = file:pread(File,8,0),
            {ok,AtEight} = cur(File),
            Vector = file:pread(File,[{0,0},{2,1},{8,0}]),
            {ok,[Edge,<<255>>,Edge]} = Vector,
            {ok,AtEight} = cur(File),
            io:format("~p_zero ~w~n",[Layer,{{ok,<<>>},3,Zero,AtOne,Zero,AtEight,Vector,AtEight}]),
            {ok,1} = file:position(File,{bof,1}),
            ok = file:truncate(File),
            eof = file:read(File,1),
            io:format("~p ~w~n",[Layer,{3,ReadAt,EndAt,WriteAt,Next,3}])
        after
            ok = file:close(File)
        end
    end,[raw,server]).

cur(File) -> file:position(File,{cur,0}).
