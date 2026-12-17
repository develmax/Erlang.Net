-module(retired_messages).
-export([run/4,keep/4]).
run(K,V,Context,Pid) ->
    record_event(Context,K,V),
    Pid ! {validate,K,V},
    ok.
keep(K,V,Context,Pid) ->
    record_event(Context,K,V),
    Pid ! {validate,K,V},
    K.
record_event(C,K,V) -> put(C,{K,V}).
