-module(orders).
-export([main/0, start/2, start_phase/3, prep_stop/1, stop/1, loop/1]).

start(normal, [checkout]) ->
    {ok, Fee} = application:get_env(fee),
    {ok, spawn_link(orders, loop, [Fee]), running}.

start_phase(ready, normal, []) ->
    io:format("orders ready~n", []).

main() ->
    {ok, Root} = application:get_supervisor(orders),
    Root ! {quote, self()},
    receive
        {price, Amount} -> Amount
    after 2000 ->
        {error, timeout}
    end.

loop(Fee) ->
    receive
        {quote, Caller} ->
            Caller ! {price, price:value() + Fee},
            loop(Fee)
    end.

prep_stop(running) -> prepared.

stop(prepared) ->
    io:format("orders stopped~n", []).
