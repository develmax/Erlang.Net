#!/usr/bin/env escript
%%! +S 1:1

main([Dir]) ->
  S = fun(F,X) -> try apply(erl_comment_scan,F,[X]) of V -> {ok,V} catch C:R -> {C,R} end end,
  Texts = [
    {empty, []}, {no_comment,"-module(x).\n"},
    {preamble,"#!/usr/bin/env escript\n%%! -smp enable\n%% notes\n\nf()->ok. %tail\n      %% indent"},
    {merge_block,"% alpha\n% beta\n  % gamma\n  % delta\n% epsilon\n\n% last"},
    {tabs,"\t% at8\n \t% at8\nabc\t \t% at16\nx\t% padding"},
    {quotes,"\"inside%\" % outside\n'quoted%' % yes\n$% % char\n$\\% % escapedchar\n\"\\\"%\" % escapedquote\n'\\'%a' % escapedatom"},
    {triple,"\"\"\"\n%% not ordinary?\n\"\"\"\n%% end\n"},
    {eols,"%cr\r%lf\n%crlf\r\n%eof"},
    {quote_multiline,"\"abc\n% within\nxyz\" % after\r'aa\r% within2\rzz' % after2"},
    {escaping,"$\\123% after-octal\n$\\x{25}% after-hex\n\"x\\\n% interior\" % exterior"},
    {eof_quote,"\"unterminated % comment?"}, {eof_char,"$"}, {eof_escape,"$\\"},
    {trailing_whitespace,"% a \t  \n% \t"},
    {unicode,[16#1f600,32,37,32,16#e9,10,9,37,16#1f600]},
    {binary,<<"% not charlist">>}, {atom,bad}, {integer,42},
    {deep_list,["%",[97]]}, {improper,[37,97|bad]}, {negative,[-1,37,97]},
    {noninteger,[bad,37,97]}
  ],
  T = [{N,F,X,S(F,X)} || {N,X} <- Texts, F <- [string,scan_lines]],
  Raw = [
    {empty,[]}, {oracle_scan,erl_comment_scan:scan_lines("% a\n% b\n  % c\n  % d")},
    {forward,[{1,1,0,"a"},{2,1,0,"b"}]},
    {reverse,[{2,1,0,"b"},{1,1,0,"a"}]},
    {gap,[{4,1,0,"d"},{2,1,0,"b"}]},
    {indent,[{3,3,2,"c"},{2,3,2,"b"},{1,1,0,"a"}]},
    {inline,[{2,3,0,"b"},{1,3,0,"a"}]},
    {weird_text,[{2,1,0,foo},{1,1,0,bar}]},
    {invalid,bad}, {invalid_entry,[bad]}, {invalid_tuple,[{1,2,3}]},{improper,[{1,1,0,"a"}|x]}
  ],
  J=[{N,join_lines,X,S(join_lines,X)} || {N,X} <- Raw],
  Files=[
    {empty,<<>>},{plain,<<"%% basic",10>>},
    {utf8,<<37,37,32,195,169,10>>},{utf8_bom,<<239,187,191,37,37,32,195,169,10>>},
    {latin1_fallback,<<37,37,32,233,10>>},
    {latin1_decl,<<"%% coding: latin-1",10,37,37,32,233,10>>},
    {latin1_decl_utf8_bytes,<<"%% coding: latin-1",10,37,37,32,195,169,10>>},
    {utf8_decl_bad,<<"%% coding: utf-8",10,37,37,32,233,10>>},
    {utf8_decl_incomplete,<<"%% coding: utf-8",10,37,37,32,195>>},
    {utf8_decl_second,<<"#!/bin/escript",10,"%% coding: utf-8",10,37,37,32,233,10>>},
    {utf8_decl_third,<<"#!/bin/escript",10,"%% another",10,"%% coding: utf-8",10,37,37,32,233,10>>},
    {unsupported_decl,<<"%% coding: utf-16",10,37,37,32,233,10>>}
  ],
  Fs=lists:flatmap(fun({N,B})->P=filename:join(Dir,atom_to_list(N)++".erl"),ok=file:write_file(P,B), [{N,file,B,S(file,P)},{N,file_binary_filename,B,S(file,list_to_binary(P))}] end,Files),
  FileArgs=[{missing,filename:join(Dir,"absent-do-not-create.erl")},{directory,Dir},{bad_integer,42},{bad_tuple,{bad}},{bad_deep,[bad]},{empty_name,[]},{nul_name,[0]},{missing_atom,unlikely_erl_comment_scan_fixture_missing}],
  Nested = [{bad_tail,[37,bad]},{bad_before_space,[37,bad,32]},
    {bad_between_ascii,[37,97,bad,98]},{negative_payload,[37,-1]},{invalid_codepoint,[37,1114112]},
    {empty_nested,[37,[]]},{trim_nested,[37,[32,9]]},{preserve_nested,[37,[97,32]]},
    {nested_after_ascii,[37,97,[32]]},{empty_after_ascii,[37,97,[]]},
    {trim_binary,[37,<<32>>]},{preserve_binary,[37,<<97>>]},{invalid_binary_payload,[37,<<255>>]},
    {combining_cluster,[37,769,32]},{unicode_ignored_space,[37,5760]},{unicode_trim_space,[37,8232]}],
  N = lists:flatmap(fun({Name, Input}) ->
    [{Name, F, Input, S(F, Input)} || F <- [string,scan_lines]]
  end, Nested),
  Out = T++J++N++Fs++[{N,file,X,S(file,X)} || {N,X} <- FileArgs],
  {ok,FD}=file:open(filename:join(Dir,"erl_comment_scan_expected.term"),[write]),
  lists:foreach(fun(V)-> io:format(FD,"~w.~n",[V]),io:format("~w~n",[V]) end,Out),ok=file:close(FD),
  ok=file:write_file(filename:join(Dir,"erl_comment_scan_expected.etf"),term_to_binary(Out,[deterministic])),
  io:format("REPORT ~ts ~p cases exports=~p~n",[Dir,length(Out),erl_comment_scan:module_info(exports)]).
