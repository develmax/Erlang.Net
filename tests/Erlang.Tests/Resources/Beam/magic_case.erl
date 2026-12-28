-module(magic_case).
-export([run/1]).

run(remote) ->
    Parent = self(),
    {Pid, M} = spawn_monitor(fun() ->
        set(atomics),
        set(single),
        set(large),
        garbage_collect(),
        Parent ! ready,
        receive stop -> ok end
    end),
    receive ready -> ok after 2000 -> exit(timeout) end,
    Value = snapshot(Pid),
    Pid ! stop,
    receive {'DOWN', M, process, Pid, normal} -> ok after 2000 -> exit(timeout) end,
    {Value, process_info(Pid, magic_ref), process_info(Pid, [magic_ref, binary])};
run(invalid) ->
    {bad(key), bad([binary, magic_ref, key]), bad([magic_ref|bad])};
run(K) ->
    [] = erase(),
    true = garbage_collect(),
    A = snapshot(self()),
    set(K),
    B = snapshot(self()),
    true = garbage_collect(),
    C = snapshot(self()),
    erase(),
    D = snapshot(self()),
    true = garbage_collect(),
    {A, B, C, D, snapshot(self())}.

set(atomics) -> put(a, atomics:new(4, []));
set(counter) -> put(b, counters:new(3, [atomics]));
set(concurrent) -> put(c, counters:new(7, [write_concurrency]));
set(single) -> put(d, binary:compile_pattern(<<"abc">>));
set(multi) -> put(e, binary:compile_pattern([<<"abc">>, <<"def">>]));
set(large) -> put(f, binary:copy(<<17>>, 512));
set(all) ->
    set(atomics), set(counter), set(concurrent),
    set(single), set(multi), set(large).

bad(Keys) ->
    try process_info(self(), Keys)
    catch C:R -> {C,R} end.

snapshot(Pid) ->
    [{magic_ref,M},{binary,B},{magic_ref,M},{binary,B}] =
        process_info(Pid,[magic_ref,binary,magic_ref,binary]),
    {magic_ref,M} = process_info(Pid,magic_ref),
    {rows(M),rows(B)}.

rows([]) -> [];
rows([{Id,Size,Count}|Rest]) when is_integer(Id), Id > 0, Count > 0 ->
    [{Size, Count}|rows(Rest)].
