-module(abandon_remote).
-export([server/0, client/0, child/3]).

server() ->
    register(abandon_target,self()),
    Port=persistent_term:get({abandon_epmd,port}),
    net_kernel:monitor_nodes(true),
    {ok,{127,0,0,1}}=application:get_env(kernel,inet_dist_use_interface),
    io:format("ready ~B~n",[Port]),
    receive installed -> io:format("installed~n",[]) after 15000 -> halt(8) end,
    receive stop -> io:format("stopped~n",[]); {nodedown,_}->io:format("disconnected~n",[]) after 25000 -> halt(7) end.

client() ->
    Controller=self(),
    {ok,{127,0,0,1}}=application:get_env(kernel,inet_dist_use_interface),
    Node=list_to_atom(os:getenv("TEST_PEER")++"@127.0.0.1"),
    []=nodes(),
    pong=net_adm:ping(Node),
    io:format("connected~n",[]),
    wait_gate(2000),
    {Owner,Monitor}=spawn_monitor(fun()->owner(Controller,Node) end),
    Ref=receive {pending,Owner,R}->R after 5000 -> error(no_ref) end,
    false=erlang:spawn_request_abandon(Ref),
    Owner ! abandon,
    receive {abandoned,Owner,Ref} -> ok after 5000 -> error(no_abandon) end,
    Other=erlang:spawn_request(Node,?MODULE,child,[Controller,Controller,unlinked],[monitor]),
    true=erlang:spawn_request_abandon(Other),
    false=erlang:spawn_request_abandon(Other),
    io:format("abandoned~n",[]),
    P=receive {ready,linked,Pid}->Pid after 5000 -> error({no_child,nodes(),net_adm:ping(Node),process_info(Owner,[status,links,messages])}) end,
    true=(node(P)=:=Node),
    receive {exit,linked,P,Owner,abandoned}->ok after 5000 -> error(no_exit) end,
    Owner ! complete,
    receive {'DOWN',Monitor,process,Owner,normal}->ok after 5000 -> error(owner_failure) end,
    Solo=receive {ready,unlinked,Y}->Y after 5000->error(no_unlinked_child) end,
    Watch=monitor(process,Solo),
    Solo ! stop,
    receive {'DOWN',Watch,process,Solo,normal}->ok after 5000->error(missing_same_peer_barrier) end,
    false=erlang:demonitor(Other,[info]),
    Ref2=erlang:spawn_request(Node,?MODULE,child,[Controller,Controller,done],[monitor]),
    Child=receive {spawn_reply,Ref2,ok,C}->C after 5000->error(no_reply) end,
    false=erlang:spawn_request_abandon(Ref2),
    receive {ready,done,Child}->ok after 5000->error(no_done_child) end,
    Child ! stop,
    receive {'DOWN',Ref2,process,Child,normal}->ok after 5000->error(missing_down) end,
    {messages,[]}=process_info(self(),messages),
    {abandon_target,Node} ! stop,
    io:format("ok pending=true unlinked=true duplicate=false foreign=false exit=abandoned completed=false~n",[]).

owner(Controller,Node) ->
    process_flag(trap_exit,true),
    Ref=erlang:spawn_request(Node,?MODULE,child,[Controller,self(),linked],[link,monitor]),
    Controller ! {pending,self(),Ref},
    receive abandon -> ok after 5000 -> error(no_foreign_check) end,
    true=erlang:spawn_request_abandon(Ref),
    false=erlang:spawn_request_abandon(Ref),
    Controller ! {abandoned,self(),Ref},
    receive complete -> ok after 15000 -> error(no_completion) end,
    false=erlang:demonitor(Ref,[info]),
    {messages,[]}=process_info(self(),messages),
    {links,[]}=process_info(self(),links),
    {monitors,[]}=process_info(self(),monitors).

child(Controller,Owner,Label) ->
    process_flag(trap_exit,true),
    case Label of linked -> abandon_target ! installed; _ -> ok end,
    Controller ! {ready,Label,self()},
    receive
        {'EXIT',Owner,Reason} -> Controller ! {exit,Label,self(),Owner,Reason};
        stop -> ok
    after 10000 -> error(missing_exit)
    end.

wait_gate(0) -> error(no_gate);
wait_gate(N) ->
    case file:read_file(os:getenv("TEST_GATE")) of
        {ok,<<"held">>} -> ok;
        {error,enoent} -> receive after 2 -> wait_gate(N-1) end;
        {ok,<<>>} -> receive after 2 -> wait_gate(N-1) end
    end.
