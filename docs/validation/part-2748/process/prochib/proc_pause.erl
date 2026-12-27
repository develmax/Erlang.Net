-module(proc_pause).
-export([enter/1,sleep/0,metadata/1,wake/1]).

sleep() ->
    receive {sleep,V}->enter(V) after 10000->exit(no_payload) end.

%% Retain the actual ancestors and initial call without introducing any
%% application-specific atom keys into the existing process dictionary.
enter(V) -> proc_lib:hibernate(?MODULE,wake,[V]).

%% A separate worker checks a real three-entry bucket and a process label.
%% The label is a primordial atom. Integer keys 0 and 8 have the same home
%% in a fresh eight-slot dictionary, independent of application load order.
metadata(V) ->
    {initial_call,{_,_,N}}=process_info(self(),initial_call),
    put(0,{present,42+N}),
    put(8,{present,43+N}),
    ok=proc_lib:set_label({sleep,17+N}),
    enter(V).

wake(V) ->
    receive
        again ->
            proc_origin ! {cycle,self()},
            proc_lib:hibernate(?MODULE,wake,[V]);
        wake ->
            receive sentinel -> ok after 10000 -> exit(no_sentinel) end,
            proc_origin ! {resumed,self(),V,get('$ancestors'),get('$initial_call'),
                           {get(0),get(8)},proc_lib:get_label(self()),process_info(self(),initial_call)},
            receive release->ok after 10000 -> exit(no_release) end
    after 10000 -> exit(no_wake)
    end.
