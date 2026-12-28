-module(abandon_worker).
-export([run/0]).

run() ->
    {parent,Owner}=process_info(self(),parent),
    Owner ! {ready,self()},
    receive stop -> ok end.
