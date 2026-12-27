-module(proc_buckets).
-export([main/1,observe/1]).

observe(Path) -> main(Path).

%% This module is loaded only after the original rows have been captured.
%% In a fresh eight-slot dictionary two colliding keys reverse their observed
%% order when their insertion order is reversed. A pair of distinct homes
%% keeps the relative order assigned by the dictionary traversal.
main(Path) ->
    {P,R}=spawn_monitor(fun() ->
        Slots=lists:seq(0,7),
        Slots=[home(8+N) || N<-Slots],
        Keys=['$initial_call','$ancestors',kept,'$process_label'],
        Homes=[{K,home(K)} || K<-Keys],
        ok=file:write_file(Path,io_lib:format("~w.~n",[Homes]))
    end),
    receive
        {'DOWN',R,process,P,normal}->ok;
        {'DOWN',R,process,P,Reason}->error({dictionary,Reason})
    after 5000->error(dict_timeout)
    end.

home(Key) ->
    [Bucket]=[N||N<-lists:seq(0,7),order(Key,N)=/=order(N,Key)],
    Bucket.

order(K,V) ->
    erase(),
    undefined=put(K,ok),
    undefined=put(V,ok),
    get_keys().
