#!/usr/bin/env escript
%%! +S 2:2
-mode(compile).

main([]) ->
    [begin
        Input = [3,1,2],
        Input = queue:to_list(queue:from_list(Input)),
        [1,2,3] = lists:sort(Input),
        -1 = erts_internal:cmp_term(1,2),
        -1 = erts_internal:cmp_term(1,2,true,false),
        try queue:from_list(bad) of _ -> error(accepted_invalid_queue) catch error:badarg -> ok end,
        {empty,{[],[]}} = queue:out(queue:new()),
        self() ! marker,
        {C,W,0} = erlang:statistics(garbage_collection),
        true = erlang:garbage_collect(),
        {C1,W1,0} = erlang:statistics(garbage_collection),
        true = C1 > C andalso W1 >= W,
        undefined = erlang:statistics(scheduler_wall_time),
        false = wall_time(Path,true),
        [{_,_,_}|_] = erlang:statistics(scheduler_wall_time),
        true = wall_time(Path,false),
        undefined = erlang:statistics(scheduler_wall_time),
        microstates(),
        false = erlang:system_flag(microstate_accounting,true),
        microstates(),
        true = erlang:system_flag(microstate_accounting,false),
        microstates(),
        {message_queue_len,1} = process_info(self(),message_queue_len),
        receive marker -> ok after 0 -> error(marker) end,
        io:format("ok ~w queue sort compare badarg empty gc scheduler_wall_time microstate_accounting mailbox~n", [Path])
    end || Path <- [public,native]].

wall_time(public,Value) -> erlang:system_flag(scheduler_wall_time,Value);
wall_time(native,Value) -> erts_internal:scheduler_wall_time(Value).

microstates() ->
    [#{id := _, type := _, counters := Counters}|_] = erlang:statistics(microstate_accounting),
    true = is_map(Counters).
