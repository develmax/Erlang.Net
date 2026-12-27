#!/usr/bin/env escript
-mode(compile).

main([Dir,Path]) ->
    {module,abandon_worker}=code:load_abs(filename:join(Dir,"abandon_worker")),
    Cases=[plain,link,monitor,both,priority,custom,alias,demonitor,reply_alias,silent,error_only,success_only],
    Rows=[{{F,Case},run(F,Case)}||F<-[2,3,4,5,internal],Case<-Cases],
    ok=file:write_file(Path,term_to_binary(Rows)),
    io:format("ok otp local=~B~n",[length(Rows)]).

opts(plain)->[];
opts(link)->[link];
opts(monitor)->[monitor];
opts(both)->[link,monitor];
opts(priority)->[{monitor,[priority]}];
opts(custom)->[{monitor,[priority,{tag,{gone,123}}]},{reply_tag,{custom,77}}];
opts(alias)->[{monitor,[{alias,explicit_unalias}]}];
opts(demonitor)->[{monitor,[{alias,demonitor}]}];
opts(reply_alias)->[{monitor,[{alias,reply_demonitor}]}];
opts(silent)->[monitor,{reply,no}];
opts(error_only)->[link,monitor,{reply,error_only}];
opts(success_only)->[monitor,{reply,success_only}].

launch(2,O)->erlang:spawn_request(fun abandon_worker:run/0,O);
launch(3,O)->erlang:spawn_request(node(),fun abandon_worker:run/0,O);
launch(4,O)->erlang:spawn_request(abandon_worker,run,[],O);
launch(5,O)->erlang:spawn_request(node(),abandon_worker,run,[],O);
launch(internal,O)->erts_internal:spawn_request(abandon_worker,run,[],O).

run(F,Case) ->
    process_flag(trap_exit,true),
    self() ! sentinel,
    Options=opts(Case),
    Ref=launch(F,Options),
    true=is_reference(Ref),
    Early=erlang:spawn_request_abandon(Ref),
    Second=erlang:spawn_request_abandon(Ref),
    Removed=erlang:demonitor(Ref,[info]),
    Again=erlang:demonitor(Ref,[info]),
    Alias=erlang:unalias(Ref),
    {Reply,Pid,Order}=case receive Item->Item after 5000->error(no_message) end of
        sentinel ->
            receive
                {Tag,Ref,ok,P} -> {Tag,P,ordinary};
                {ready,P} -> {none,P,suppressed}
            after 5000->error(no_result) end;
        {Tag,Ref,ok,P} ->
            receive sentinel -> ok after 0->error(lost) end,
            {Tag,P,priority}
    end,
    case Reply of none->ok; _->receive {ready,Pid}->ok after 5000->error(no_child) end end,
    {links,Links}=process_info(Pid,links),
    {monitored_by,[]}=process_info(Pid,monitored_by),
    {priority_messages,false}=process_info(self(),priority_messages),
    Link=Links=:=[self()],
    true=(Links=:=[] orelse Link),
    Watch=monitor(process,Pid),
    Pid ! stop,
    receive {'DOWN',Watch,process,Pid,normal}->ok after 5000->error(no_down) end,
    case Link of true->receive {'EXIT',Pid,normal}->ok after 5000->error(no_exit) end; false->ok end,
    {messages,[]}=process_info(self(),messages),
    Late=erlang:spawn_request_abandon(Ref),
    {Early,Second,Removed,Again,Alias,Reply,Order,Link,Late}.
