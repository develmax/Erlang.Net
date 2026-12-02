-module(dispatcher).
-export([keep/1,start/1,result/4]).
keep(Options) -> put(dispatcher_trace, [keep]), Options.
start(Listeners) -> put(dispatcher_trace, [start|get(dispatcher_trace)]), Listeners.
result(Server, Serial, Test, Options) ->
    put(dispatcher_trace, [result|get(dispatcher_trace)]),
    Options = Serial,
    case Server of
        accept -> {ok, Test};
        reject -> {error, Test};
        other -> {unexpected, Test}
    end.
