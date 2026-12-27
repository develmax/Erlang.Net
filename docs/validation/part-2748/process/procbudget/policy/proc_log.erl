-module(proc_log).
-export([collect/1]).

collect(Binary) ->
    undefined=put(0,Binary),
    true=erlang:garbage_collect(),
    Binary=get(0),
    ok.
