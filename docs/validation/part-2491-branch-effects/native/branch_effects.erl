-module(branch_effects).
-export([run/1,keep/1,format/3,lookup/1,record/2]).
run(K) ->
    X = ?MODULE:lookup(K),
    case X >= 0 of
        true ->
            Y = ?MODULE:record(K,X),
            ?MODULE:record(K,Y-1),
            true;
        false ->
            ?MODULE:record(skip,ignored),
            false
    end.
keep(K) ->
    X = ?MODULE:lookup(K),
    case X >= 0 of
        true -> ?MODULE:record(K,X), K;
        false -> ?MODULE:record(skip,ignored), K
    end.
format({log,Target},F,A) ->
    ?MODULE:record(Target,io_lib:format(F,A)),
    ok;
format(Opts,F,A) ->
    Target = proplists:get_value(log,Opts),
    ?MODULE:record(Target,io_lib:format(F,A)),
    ok.
lookup(K) -> get(K).
record(K,V) -> put(last,{K,V}), V.
