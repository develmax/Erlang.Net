-module(launch_policy).
-export([worker/0]).

worker() ->
    {parent, Parent} = erlang:process_info(self(), parent),
    Binding = erlang:process_flag(scheduler, 0),
    Async = erlang:process_flag(async_dist, false),
    Parent ! {ready, self(), Binding, Async},
    receive stop -> ok end.
