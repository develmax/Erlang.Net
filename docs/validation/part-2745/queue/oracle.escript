#!/usr/bin/env escript
%%! +S 2:2 +A 1
-mode(compile).

main([Dir, File]) ->
    Root = code:root_dir(),
    {ok, Version} = file:read_file(filename:join([Root,"releases","29","OTP_VERSION"])),
    "29.2.1" = string:trim(binary_to_list(Version)),
    {module,queue_custody} = code:load_abs(filename:join(Dir,"queue_custody")),
    Result = queue_custody:run(),
    ok = file:write_file(File, io_lib:format("~0p~n", [Result])).
