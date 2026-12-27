#!/usr/bin/env escript
%%! +S 2:2 +A 1
-mode(compile).
main([Dir]) ->
    {module,callback_roots}=code:load_abs(filename:join(Dir,"callback_roots")),
    Keys=[{Op,N} || Op <- [map,filtermap,foldl,nested], N <- [0,1,3,9]],
    Data = [{K,callback_roots:run(K)} || K <- Keys],
    lists:foreach(fun({K,_})-> io:format("~0p~n",[K]) end,Data),
    ok=file:write_file(filename:join(Dir,"callback_roots.etf"),term_to_binary(Data)).
