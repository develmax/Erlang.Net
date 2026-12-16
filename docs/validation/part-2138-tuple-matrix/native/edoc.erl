-module(edoc).
-export([file/2,files/2]).
files(["a.erl","b.erl"],Opts)->true=is_list(Opts),io:format("edoc files ~p~n",[Opts]),ok.
file(test,[]) -> io:format("edoc parsed arguments~n",[]).
