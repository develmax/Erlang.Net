#!/usr/bin/env escript
-mode(compile).

main([Directory,Path,_]) ->
    L=beam_fixture_local,
    File=filename:join(Directory,atom_to_list(L)++".beam"),
    {ok,B}=file:read_file(File),
    {module,L}=code:load_binary(L,File,B),
    A=erts_internal:trace_session_create(first,self(),[]),
    B2=erts_internal:trace_session_create(second,self(),[]),
    Loop={L,loop,2},
    Run={L,run,0},
    Gone={L,loop,3},
    Info=fun(MFA) -> erts_internal:trace_info(any,MFA,session) end,
    Row=fun(K,Call) ->
        R={K,Call(),Info(Loop),Info(Run),Info(Gone)},
        io:format("~w~n",[R]), R
    end,
    try
        Before=[
            Row(initial,fun()->ok end),
            Row(legacy,fun()->erlang:trace_pattern(Loop,true,[local]) end),
            Row(second,fun()->erts_internal:trace_pattern(B2,Loop,true,[local]) end),
            Row(first,fun()->erts_internal:trace_pattern(A,Loop,true,[local]) end),
            Row(global,fun()->erlang:trace_pattern(Run,true,[global]) end),
            Row(public,fun()->erts_internal:trace_pattern(A,Run,true,[local]) end),
            Row(global2,fun()->erts_internal:trace_pattern(B2,Run,true,[global]) end)
        ],
        {module,L}=code:load_binary(L,File,B),
        After=[
            Row(reloaded,fun()->ok end),
            Row(firstAgain,fun()->erts_internal:trace_pattern(A,Loop,true,[local]) end),
            Row(destroyed,fun()->erts_internal:trace_session_destroy(A) end)
        ],
        Rows=Before++After,
        ok=file:write_file(Path,term_to_binary(Rows)),
        ok=verify(Rows),
        io:format("captured ~B~n",[length(Rows)])
    after
        catch erts_internal:trace_session_destroy(A),
        catch erts_internal:trace_session_destroy(B2)
    end.

verify(Rows) ->
    First={first,0},
    Second={second,1},
    Legacy={legacy,default},
    Empty={session,[]},
    Absent={session,undefined},
    FirstOnly={session,[First]},
    LegacyOnly={session,[Legacy]},
    All={session,[Legacy,Second,First]},
    [
        {initial,ok,Empty,Empty,Absent},
        {legacy,1,LegacyOnly,Empty,Absent},
        {second,1,{session,[Legacy,Second]},Empty,Absent},
        {first,1,All,Empty,Absent},
        {global,1,All,LegacyOnly,Absent},
        {public,1,All,{session,[First,Legacy]},Absent},
        {global2,1,All,{session,[First,Legacy,Second]},Absent},
        {reloaded,ok,Empty,Empty,Absent},
        {firstAgain,1,FirstOnly,Empty,Absent},
        {destroyed,true,Empty,Empty,Absent}
    ]=Rows,
    ok.

