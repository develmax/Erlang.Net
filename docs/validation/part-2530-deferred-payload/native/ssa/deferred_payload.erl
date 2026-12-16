-module(deferred_payload).
-export([run/2,keep/2]).
run(Key,{ready,Data}) ->
    other:go(Key,before),
    put(Key,<<Data/binary,7>>),
    Name=atom_to_list(Key),
    put(Key,lists:reverse(Name)),
    Key.
keep(Key,{ready,Data}) ->
    other:go(Key,before),
    put(Key,<<Data/binary,7>>),
    {Key,Data}.
