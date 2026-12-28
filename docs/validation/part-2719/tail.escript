#!/usr/bin/env escript
-mode(compile).
-export([probe/1]).
main(_) ->
  spawn(?MODULE,probe,[self()]),
  receive M -> io:format("~p~n",[M]) end,
  {ok,B}=escript:extract(escript:script_name(),[compile_source]),
  {beam_file,_,_,_,_,Fs}=beam_disasm:file(proplists:get_value(source,B)),
  io:format("~p~n",[[I||{function,probe,_,_,I}<-Fs]]).
probe(P) -> P ! query(self(),[stack_size,reductions]).
query(P,K) -> process_info(P,K).
