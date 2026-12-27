#!/usr/bin/env escript
%%! +S 2:2 +A 2
-mode(compile).

main([Dir]) ->
    Modules = [gen_sys_observer391,gen_sys_server391,gen_status_callback391,
               gen_status_legacy391,gen_server_SUITE],
    [begin
        {module,M} = code:load_abs(filename:join(Dir,atom_to_list(M)))
    end || M <- Modules],
    Profiles = gen_sys_observer391:run_stacks(all),
    5 = length(Profiles),
    [72 = length(Rows) || {_,Rows} <- Profiles],
    ok = gen_server_SUITE:reply_by_alias_with_payload([]),
    ok = file:write_file(filename:join(Dir,"observer.etf"),term_to_binary({Profiles,ok})).
