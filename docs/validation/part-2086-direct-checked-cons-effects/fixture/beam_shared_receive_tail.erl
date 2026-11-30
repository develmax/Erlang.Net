-module(beam_shared_receive_tail).
-export([drain/1, guarded/1, payload/1, repeated/1, receive_chain/2, monitor_list/1, send_list/2]).

drain(Key) ->
    receive
        {packet, Key, _Ignored} -> drain(Key);
        {stopped, Key} -> drain(Key);
        {failed, Key} -> drain(Key)
    after 0 ->
        drained
    end.

guarded(Key) ->
    receive
        {packet, Key, Data} when Data =:= wanted -> guarded(Key);
        {stopped, Key} -> guarded(Key);
        {failed, Key} -> guarded(Key)
    after 0 ->
        guarded_timeout
    end.

payload(Key) ->
    receive
        {packet, Key, Data} -> Data;
        {stopped, Key} -> payload(Key);
        {failed, Key} -> payload(Key)
    after 0 ->
        payload_timeout
    end.

repeated(Key) ->
    receive
        {packet, Key, _Same, _Same} -> repeated(Key);
        {stopped, Key} -> repeated(Key);
        {failed, Key} -> repeated(Key)
    after 0 ->
        repeated_timeout
    end.

receive_chain(Reference, Observer) ->
    receive {begin_step, Reference} -> erlang:send(Observer, began) end,
    receive
        {end_step, Reference} ->
            notify(Observer, Reference),
            receive {result, Reference, Result} -> Result end
    end.

notify(Observer, _Reference) -> erlang:send(Observer, ended).

monitor_list([Pid|Rest]) ->
    Ref = erlang:monitor(process, Pid),
    receive
        {'DOWN', Ref, process, Pid, _} -> monitor_list(Rest)
    end;
monitor_list([]) -> ok.

send_list([Pid|Rest], Msg) ->
    Pid ! Msg,
    send_list(Rest, Msg);
send_list([], _) -> ok.