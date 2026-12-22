#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).

main([Output]) ->
    Missing = otp_update_missing_table,
    Cases = [{io,printable_range,[]}, {io_lib,format,["~5..0B ~s",[17,"ok"]]},
             {io_lib,format,["~p",[{ok,[1,2]}]]}, {io_lib,format,["~s",[42]]},
             {erl_scan,string,["{ok,42}."]}, {erl_scan,string,["1 + 2."]},
             {erl_parse,abstract,[#{a => 1}]}, {erl_parse,abstract,[<<1,2,3>>]},
             {erl_parse,parse_term,[[{'{',1},{atom,1,ok},{'}',1},{dot,1}]]},
             {dets,info,[Missing,size]}, {dets,lookup,[Missing,k]},
             {dets,member,[Missing,k]}, {dets,insert,[Missing,{k,v}]},
             {dets,delete,[Missing,k]}, {dets,first,[Missing]}, {dets,sync,[Missing]}],
    %% The five server cases run in CodeBackendChecks and DetsBackendChecks after boot.
    false = code:is_loaded(Missing),
    non_existing = code:which(Missing),
    {error,nofile} = code:ensure_loaded(Missing),
    [] = dets:all(),
    {error,not_owner} = dets:close(Missing),
    Rows = [[M,F,A,try {ok,apply(M,F,A)} catch Class:Reason -> {Class,Reason} end] || {M,F,A} <- Cases],
    ok = file:write_file(Output,term_to_binary({erl_features:keywords(),Rows}),[exclusive]).
