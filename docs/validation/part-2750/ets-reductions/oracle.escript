#!/usr/bin/env escript
-mode(compile).

main([Directory,Mode,Destination]) ->
    Image=filename:join(Directory,"arithmetic_work"),
    {module,arithmetic_work}=code:load_abs(Image),
    {beam_file,_,_,_,_,Code}=beam_disasm:file(Image++".beam"),
    ok=file:write_file(Destination++".disasm",io_lib:format("~w~n",[Code])),
    Rows=arithmetic_work:run(list_to_atom(Mode)),
    io:format("~p ~p~n",[length(Rows),lists:sum([length(R)||{_,R}<-Rows])]),
    ok=file:write_file(Destination,term_to_binary(Rows)).
