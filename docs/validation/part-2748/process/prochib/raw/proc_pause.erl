-module(proc_pause).
-export([enter/1,sleep/0,wake/1]).

sleep() ->
    receive {sleep,V}->enter(V) after 10000->exit(no_payload) end.

-ifdef(DYNAMIC).
enter(V) ->
    {_,_,Arity}=get('$initial_call'),
    put(kept,{present,42+Arity}),
    ok=proc_lib:set_label({sleep,17+Arity}),
    proc_lib:hibernate(?MODULE,wake,[V]).
-else.
enter(V) ->
    put(kept,{present,42}),
    ok=proc_lib:set_label({sleep,17}),
    proc_lib:hibernate(?MODULE,wake,[V]).

-endif.

wake(V) ->
    receive
        again -> proc_lib:hibernate(?MODULE,wake,[V]);
        wake ->
            receive sentinel -> ok after 10000 -> exit(no_sentinel) end,
            proc_origin ! {resumed,self(),V,
                           get('$ancestors'),get('$initial_call'),get(kept),
                           proc_lib:get_label(self()),process_info(self(),initial_call)},
            receive release->ok after 10000 -> exit(no_release) end
    after 10000 -> exit(no_wake)
    end.
