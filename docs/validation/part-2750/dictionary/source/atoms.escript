#!/usr/bin/env escript
-mode(compile).

main([Dir]) ->
    Info = filename:join([code:root_dir(), "releases", "29", "OTP_VERSION"]),
    {ok, VersionBin} = file:read_file(Info),
    "29.2.1" = string:trim(binary_to_list(VersionBin)),
    Parent = self(),
    {Pid, Ref} = spawn_monitor(fun() ->
        Names = [<<"dictionary_probe_atom_", N>> || N <- lists:seq($a,$h)],
        Fresh = [ordinal(Name) || Name <- Names],
        Cases = [{Atom, Index, home(Atom)} || {Atom, Index} <- Fresh],
        true = lists:all(fun({_, Index, Low}) -> Index rem 8 =:= Low end, Cases),
        Integers = [{I,home(I)} || I <- lists:seq(8,15)],
        true = lists:all(fun({I, Low}) -> I rem 8 =:= Low end, Integers),
        Existing = [ '$initial_call', '$ancestors', kept, '$process_label' ],
        Homes = [{Key, home(Key)} || Key <- Existing],
        Parent ! {self(), {Cases,Integers,Homes}}
    end),
    receive
        {Pid, Results} ->
            File = filename:join(Dir, "native-atoms.etf"),
            ok = file:write_file(File, term_to_binary(Results), [exclusive]),
            io:format("OTP 29.2.1 schedulers ~B atom homes ~w~n",
                      [erlang:system_info(schedulers_online), Results]);
        {'DOWN', Ref, process, Pid, Failure} -> error({worker, Failure})
    after 10000 -> error(timeout)
    end,
    receive {'DOWN', Ref, process, Pid, normal} -> ok after 5000 -> error(exit_timeout) end.

ordinal(Name) ->
    Before = erlang:system_info(atom_count),
    Key = binary_to_atom(Name, utf8),
    After = erlang:system_info(atom_count),
    1 = After - Before,
    {Key, Before}.

home(Key) ->
    [Slot] = [I || I <- lists:seq(0,7), order(Key,I) =/= order(I,Key)],
    Slot.

order(First, Second) ->
    _ = erase(),
    undefined = put(First, 1),
    undefined = put(Second, 1),
    true = garbage_collect(),
    Values = get(),
    Keys = get_keys(),
    Keys = get_keys(1),
    Keys = [K || {K,1} <- Values],
    {dictionary, Values} = process_info(self(),dictionary),
    Values = erase(),
    [] = get(),
    Keys.
