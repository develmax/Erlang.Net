#!/usr/bin/env escript
%%! +S 1:1 +SDcpu 1 +SDio 1 -noshell
%% SPDX-License-Identifier: Apache-2.0
%% Run each mode in a distinct empty directory under the pinned 29.2.1 VM.
%% The controller mode uses the retained Apache-2.0 application_controller.erl
%% with only the private process/module and table names changed after epp.
-mode(compile).

-define(AC,application_controller).
-define(PRIVATE,environment_test_controller).
-define(TABLE,environment_test_table).
-define(NAME,owners).
-define(LOG,disk_log).
-define(SERVER,disk_log_server).
-define(SUP,disk_log_sup).
-define(SAFE,kernel_safe_sup).
-define(WAIT,5000).

main([Mode]) ->
    {ok,Version}=file:read_file(filename:join([code:root_dir(),"releases","29","OTP_VERSION"])),
    "29.2.1"=string:trim(binary_to_list(Version)),
    {ok,[]}=file:list_dir("."),
    {ok,[{application,kernel,_}=Kernel]}=file:consult(filename:join([code:lib_dir(kernel),"ebin","kernel.app"])),
    Real=whereis(?AC),
    true=is_pid(Real),
    Real=ets:info(ac_tab,owner),
    undefined=application:get_env(kernel,shutdown_func),
    io:format("Stock controller ETS read_concurrency ~p~n",[ets:info(ac_tab,read_concurrency)]),
    Safe=whereis(?SAFE),
    true=is_pid(Safe),
    process_flag(trap_exit,true),
    remember(client,self()),
    {File,Commands}=case Mode of
        "environment" ->
            put(controller,?AC),
            put(table,ac_tab),
            remember(controller,Real),
            {"kernel_safe_environment.etf",environment()};
        "controller" ->
            ok=private_controller(),
            put(controller,?PRIVATE),
            put(table,?TABLE),
            {"kernel_safe_controller.etf",controller()};
        "owners" ->
            put(controller,?AC),
            put(table,ac_tab),
            remember(controller,Real),
            remember(safe,Safe),
            undefined=whereis(?SERVER),
            undefined=whereis(?SUP),
            {"kernel_safe_owners.etf",owners()}
    end,
    put(descriptor,Kernel),
    Keys=[start_boot_server,start_disk_log,start_pg,boot_server_slaves],
    Previous=[{K,application:get_env(kernel,K)} || K<-Keys],
    Rows=try [observe(C)||C<-Commands]
         after
             lists:foreach(fun({K,undefined})->application:unset_env(kernel,K);
                              ({K,{ok,V}})->application:set_env(kernel,K,V)
                           end,Previous)
         end,
    Real=whereis(?AC),
    Real=ets:info(ac_tab,owner),
    Safe=whereis(?SAFE),
    {ok,Paths}=file:list_dir("."),
    Files=[begin {ok,B}=file:read_file(P),{P,B} end||P<-lists:sort(Paths)],
    Calls=lists:usort([{M,F,length(A)}||{{M,F,A},_}<-Rows,M=/=check]),
    Bytes=term_to_binary({Kernel,Calls,Rows,Files},[deterministic,{minor_version,2}]),
    ok=file:write_file(File,Bytes,[exclusive]),
    io:format("~s ~p rows ~p direct signatures ~p files ~p bytes~n",
              [Mode,length(Rows),length(Calls),length(Files),byte_size(Bytes)]).

%% No loaded OTP service is replaced or stopped. Keep the source path fixed
%% relative to this tool and check source and include hashes in the replay.
private_controller() ->
    undefined=whereis(?PRIVATE),
    undefined=ets:whereis(?TABLE),
    false=code:is_loaded(?PRIVATE),
    Dir=filename:dirname(escript:script_name()),
    Otp=filename:join([Dir,"..","..","..","src","Otp","Original","Foundation","Erlang.Otp.Kernel.Beam","Otp"]),
    Source=filename:join([Otp,"src","application_controller.erl"]),
    {ok,Forms}=epp:parse_file(Source,[filename:dirname(Source),filename:join(Otp,"include")],[]),
    []=[E || {error,_}=E<-Forms],
    Changed=rename(Forms),
    true=length(Forms)=:=length(Changed),
    true=Forms=:=restore(Changed),
    Info=fun(A)->length([ok || {atom,_,N}<-nodes_in(Forms),N=:=A]) end,
    io:format("Private module 1 declaration, ~p module atoms, ~p table atoms~n",[Info(?AC),Info(ac_tab)]),
    {ok,?PRIVATE,Code}=compile:forms(Changed,[binary,report_errors]),
    {module,?PRIVATE}=code:load_binary(?PRIVATE,Source,Code),
    ok.

nodes_in({atom,_,_}=Atom)->[Atom];
nodes_in(T) when is_tuple(T)->nodes_in(tuple_to_list(T));
nodes_in([H|T])->nodes_in(H)++nodes_in(T);
nodes_in(_)->[].

rename({attribute,L,module,?AC})->{attribute,L,module,?PRIVATE};
rename({atom,L,?AC})->{atom,L,?PRIVATE};
rename({atom,L,ac_tab})->{atom,L,?TABLE};
rename(T) when is_tuple(T)->list_to_tuple(rename(tuple_to_list(T)));
rename([H|T])->[rename(H)|rename(T)];
rename(X)->X.

restore({attribute,L,module,?PRIVATE})->{attribute,L,module,?AC};
restore({atom,L,?PRIVATE})->{atom,L,?AC};
restore({atom,L,?TABLE})->{atom,L,ac_tab};
restore(T) when is_tuple(T)->list_to_tuple(restore(tuple_to_list(T)));
restore([H|T])->[restore(H)|restore(T)];
restore(X)->X.

remember(Label,Pid) when is_pid(Pid)->
    put({pid,Label},Pid),
    put({label,Pid},Label),
    Pid.

pid(Label)->
    Pid=get({pid,Label}),
    true=is_pid(Pid),
    Pid.

expand('$client')->self();
expand('$kernel')->get(descriptor);
expand([H|T])->[expand(H)|expand(T)];
expand(T) when is_tuple(T)->list_to_tuple([expand(X)||X<-tuple_to_list(T)]);
expand(X)->X.

strip(?PRIVATE)->?AC;
strip(?TABLE)->ac_tab;
strip(Pid) when is_pid(Pid)->
    Key=get({label,Pid}),
    true=Key=/=undefined,
    Key;
strip(X) when is_reference(X);is_function(X);is_port(X)->error({unexpected_identity,X});
strip(T) when is_tuple(T)->list_to_tuple([strip(X)||X<-tuple_to_list(T)]);
strip([H|T])->[strip(H)|strip(T)];
strip(X)->X.

observe({check,F,A}=Cmd)->
    {Cmd,{returned,strip(check(F,expand(A)))}};
observe({Mod,F,A}=Cmd)->
    M=case Mod of ?AC->get(controller);_->Mod end,
    true=lists:member(M,[application,kernel,?AC,?PRIVATE,?LOG,?SERVER]),
    Result=try apply(M,F,expand(A)) of
        {ok,Pid}=Success when M=:=?PRIVATE,F=:=start,is_pid(Pid)->
            remember(controller,Pid),
            io:format("Private controller ETS read_concurrency ~p~n",[ets:info(?TABLE,read_concurrency)]),
            {returned,strip(Success)};
        Reply->{returned,strip(Reply)}
    catch
        Class:Reason:Stack->
            [{Module,Function,Args,_}|_]=Stack,
            Arity=if is_integer(Args)->Args;true->length(Args) end,
            {Class,strip(Reason),{strip(Module),Function,Arity}}
    end,
    {Cmd,Result}.

environment()->
    Name=environment_test_app,
    Child=environment_test_child,
    Desc={application,Name,[{description,"example"},{id,"id"},{vsn,"1"},
           {modules,[environment_test_module,environment_test_extra]},
           {registered,[environment_test_name]},{applications,[kernel,stdlib]},
           {optional_applications,[stdlib]},{included_applications,[Child]},
           {env,[{answer,42}]},{mod,{environment_test_module,[arg]}},
           {maxP,7},{maxT,8},{start_phases,[{ready,[]}]}]},
    Keys=[description,id,vsn,modules,maxP,maxT,registered,included_applications,
          optional_applications,applications,env,mod,start_phases,unknown,{invalid,key}],
    [{check,table,[]},
     {application,get_key,[kernel,vsn]},
     {application,get_env,[Name,missing]},
     {application,get_env,[Name,missing,{default,1}]},
     {application,get_all_env,[Name]},
     {application,get_key,[Name,env]},
     {application,get_all_key,[Name]},
     {application,get_application,[environment_test_module]},
     {?AC,get_loaded,[Name]},
     {?AC,get_application,['$client']},
     {?AC,get_master,[Name]},
     {?AC,start_type,['$client']},
     {?AC,get_pid_env,['$client',missing]},
     {?AC,get_pid_key,['$client',env]},
     {?AC,get_pid_all_env,['$client']},
     {?AC,get_pid_all_key,['$client']},
     {?AC,is_running,[Name]},
     {?AC,is_running,[42]},
     {application,set_env,[Name,answer,undefined]},
     {application,get_env,[Name,answer]},
     {application,get_env,[Name,answer,fallback]},
     {application,get_key,[Name,env]},
     {application,set_env,[Name,answer,<<0,255>>,infinity]},
     {application,get_all_env,[Name]},
     {application,unset_env,[Name,answer,1000]},
     {application,unset_env,[Name,missing]},
     {application,load,[{application,Child,[]}]},
     {application,load,[Desc]},
     {application,load,[Name]},
     {application,load,[Desc]},
     {application,get_application,[environment_test_module]},
     {?AC,get_loaded,[Desc]},
     {application,get_all_key,[Name]}]++
    [{application,get_key,[Name,Key]}||Key<-Keys]++
    [{application,set_env,[[{Name,[{answer,{new,<<1,2,3>>}}]}]]},
     {application,get_env,[Name,answer]},
     {application,get_key,[Name,env]},
     {application,unload,[Name]},
     {application,get_all_key,[Name]},
     {application,get_env,[Name,answer]},
     {?AC,get_loaded,[Child]},
     {application,unload,[Name]},
     {application,load,[{application,Name,[{mod,bad}]}]},
     {application,load,[{application,Name,[{env,[{dup,1},{dup,2}]}]}]},
     {application,load,[{application,Name,invalid}]},
     {application,load,[{application,42,[]}]},
     {?AC,get_loaded,[{bad,app}]},
     {application,set_env,[not_a_list]},
     {application,set_env,[[{Name,[bad]}],[]]},
     {application,set_env,[Name,answer,0,bad]},
     {application,unset_env,[Name,answer,bad]},
     {application,which_applications,[bad]}]++
    [{?AC,set_env,[C,[]]} || C<-
        [bad,[bad],[{Name,bad}],[{12,[]}],[{Name,[]},{Name,[]}],
         [{Name,[bad]}],[{Name,[{bad,1},{bad,2}]}],[{Name,[{42,true}]}],
         [{kernel,[{distributed,[{bad,3,not_a_list}]}]}]]]++
    [{?AC,do_config_diff,[Now,Before]}||{Now,Before}<-
       [{[],[]},{[],[{one,1},{two,2}]},{[{a,0},{b,2}],[]},
        {[{a,1},{b,1.0},{c,3},{d,4}],[{a,1},{b,1},{f,0},{e,0}]},
        {[{x,1},{y,2},{a,1},{z,3}],[{a,0}]}]]++
    [{kernel,init,[safe]},
     {kernel,init,[wrong]},
     {application,set_env,[kernel,start_boot_server,true]},
     {kernel,init,[safe]},
     {application,set_env,[kernel,boot_server_slaves,[{127,0,0,1}]]},
     {application,set_env,[kernel,start_pg,true]},
     {application,set_env,[kernel,start_disk_log,true]},
     {kernel,init,[safe]},
     {application,set_env,[kernel,start_boot_server,1]},
     {application,set_env,[kernel,start_pg,{ok,true}]},
     {kernel,init,[safe]},
     {application,unset_env,[kernel,start_disk_log]},
     {application,unset_env,[kernel,start_pg]},
     {application,unset_env,[kernel,boot_server_slaves]},
     {application,unset_env,[kernel,start_boot_server]},
     {kernel,init,[safe]}].

controller()->
    Name=private_env_test,
    Desc={application,Name,[{description,"private"},{modules,[private_env_test]},
                           {env,[{one,original}]}]},
    Other={application,private_other,[]},
    [{check,table,[]},
     {?AC,get_env,[Name,one]},
     {?AC,get_env,[Name,one,fallback]},
     {?AC,get_all_env,[Name]},
     {?AC,get_key,[Name,env]},
     {?AC,get_key,[Name,unknown]},
     {?AC,get_loaded,[Name]},
     {?AC,set_env,[Name,one,1]},
     {?AC,unset_env,[Name,one]},
     {?AC,info,[]},
     {?AC,start,['$kernel']},
     {check,table,[]},
     {check,boot_snapshot,[]},
     {?AC,info,[]},
     {?AC,which_applications,[]},
     {?AC,which_applications,[infinity]},
     {?AC,loaded_applications,[]},
     {?AC,get_env,[Name,one]},
     {?AC,get_env,[Name,one,fallback]},
     {?AC,get_all_env,[Name]},
     {?AC,get_key,[Name,env]},
     {?AC,get_loaded,[Name]},
     {?AC,set_env,[Name,one,first,[persistent]]},
     {?AC,set_env,[[{private_other,[{two,2},{three,3}]},{Name,[{one,second}]}],
                    [{persistent,true},{timeout,infinity}]]},
     {check,state,[]},
     {?AC,set_env,[Name,one,unretained]},
     {?AC,load_application,[Desc]},
     {?AC,get_env,[Name,one]},
     {?AC,get_all_key,[Name]},
     {check,bind,[Name]},
     {?AC,get_application,['$client']},
     {?AC,get_master,[Name]},
     {?AC,get_pid_env,['$client',one]},
     {?AC,get_pid_all_env,['$client']},
     {?AC,get_pid_key,['$client',description]},
     {?AC,get_pid_all_key,['$client']},
     {?AC,start_type,['$client']},
     {check,bind,[private_other]},
     {?AC,get_application,['$client']},
     {?AC,get_pid_env,['$client',one]},
     {?AC,get_pid_all_key,['$client']},
     {check,unbind,[private_other]},
     {check,unbind,[Name]},
     {?AC,unset_env,[Name,one,[persistent]]},
     {?AC,get_env,[Name,one]},
     {?AC,unload_application,[Name]},
     {?AC,load_application,[Desc]},
     {?AC,get_env,[Name,one]},
     {?AC,unload_application,[Name]},
     {?AC,control_application,[private_other]},
     {?AC,control_application,[private_other]},
     {check,controlled_load,[Other,{error,declined}]},
     {?AC,get_loaded,[private_other]},
     {check,controlled_load,[Other,ok]},
     {?AC,get_loaded,[private_other]},
     {?AC,unload_application,[private_other]},
     {check,unloaded,[]},
     {check,state,[]},
     {?AC,code_change,[old,{state,keep},extra]},
     {check,stop_controller,[]},
     {check,table,[]},
     {?AC,get_env,[Name,one]},
     {?AC,set_env,[Name,one,resurrect]},
     {check,parent_exit,['$kernel']},
     {check,table,[]},
     {?AC,start,['$kernel']},
     {?AC,get_env,[private_other,two,missing]},
     {check,stop_controller,[]},
     {check,table,[]}].

owners()->
    Multi=[{name,?NAME},{file,"owners.log"},{format,external}],
    Eager=[{name,eager},{file,"eager.log"},{format,external}],
    [{application,set_env,[kernel,start_disk_log,true]},
     {kernel,init,[safe]},
     {check,eager,[]},
     {check,children,[eager]},
     {check,registry,[]},
     {check,restart_registry,[]},
     {check,children,[eager]},
     {?LOG,open,[Eager]},
     {?LOG,blog,[eager,<<"flush before shutdown">>]},
     {check,stop_eager,[]},
     {check,registry,[]},
     {application,unset_env,[kernel,start_disk_log]},
     {kernel,init,[safe]},
     {check,children,[safe]},
     {?LOG,start,[]},
     {check,children,[safe]},
     {check,registry,[]},
     {?LOG,start,[]},
     {?LOG,open,[Multi]},
     {?LOG,open,[Multi]},
     {?LOG,open,[[{notify,true}|Multi]]},
     {?LOG,blog,[?NAME,<<"before|">>]},
     {check,log_info,[]},
     {check,suspend,[]},
     {check,pending,[first,[{notify,true}|Multi],0]},
     {check,pending,[conflict,[{mode,read_only}|Multi],1]},
     {check,pending,[last,Multi,2]},
     {check,resume,[]},
     {check,opened,[first]},
     {check,opened,[conflict]},
     {check,opened,[last]},
     {check,finish,[conflict,normal]},
     {check,log_info,[]},
     {check,block,[first]},
     {?LOG,balog,[?NAME,<<"queued|">>]},
     {check,log_info,[]},
     {check,finish,[first,owner_failed]},
     {?LOG,sync,[?NAME]},
     {?LOG,blog,[?NAME,<<"after">>]},
     {check,log_info,[]},
     {?LOG,close,[?NAME]},
     {check,log_info,[]},
     {check,finish,[last,normal]},
     {check,closed,[]},
     {?SERVER,get_log_pid,[?NAME]},
     {?LOG,all,[]},
     {?LOG,open,[[{linkto,none}|Multi]]},
     {?LOG,open,[[{linkto,none}|Multi]]},
     {check,log_info,[]},
     {?LOG,close,[?NAME]},
     {check,log_info,[]},
     {?LOG,close,[?NAME]},
     {?LOG,all,[]}].

check(table,[])->
    [ets:info(get(table),K)||K<-[type,protection,named_table,owner]];
check(state,[])->
    sys:get_state(get(controller));
check(boot_snapshot,[])->
    true=get(controller)=:=?PRIVATE,
    {sys:get_state(?PRIVATE),lists:sort(ets:tab2list(?TABLE))};
check(bind,[Name])->
    true=get(table)=:=?TABLE,
    ets:insert(?TABLE,{{application_master,Name},self()});
check(unbind,[Name])->
    true=get(table)=:=?TABLE,
    ets:delete(?TABLE,{application_master,Name});
check(controlled_load,[{application,Name,_}=App,Response])->
    true=get(controller)=:=?PRIVATE,
    Parent=self(),
    {Pid,Monitor}=spawn_monitor(fun()->
        Parent!{self(),?PRIVATE:load_application(App)}
    end),
    Request=receive {ac_load_application_req,Name}=Req->Req after ?WAIT->exit(load_timeout) end,
    ?PRIVATE!{ac_load_application_reply,Name,Response},
    Reply=receive {Pid,R}->R after ?WAIT->exit(reply_timeout) end,
    Reason=down(Pid,Monitor),
    %% The load reply precedes rollback. Wait for handle_info/2 to return.
    _=sys:get_state(?PRIVATE),
    {Request,Reply,Reason};
check(unloaded,[])->
    receive {ac_application_unloaded,_}=Signal->Signal after ?WAIT->exit(unload_timeout) end;
check(stop_controller,[])->
    true=get(controller)=:=?PRIVATE,
    Pid=pid(controller),
    Ref=monitor(process,Pid),
    Result=gen_server:stop(Pid),
    Reason=down(Pid,Ref),
    receive {'EXIT',Pid,Reason}->ok after ?WAIT->exit(unlinked_controller) end,
    {Result,Reason,whereis(?PRIVATE)};
check(parent_exit,[Descriptor])->
    true=get(controller)=:=?PRIVATE,
    Parent=self(),
    {Pid,Link}=spawn_monitor(fun()->
        {ok,Ac}=?PRIVATE:start(Descriptor),
        Parent!{controller,Ac},
        receive done->ok after ?WAIT->exit(parent_timeout) end
    end),
    Ac=receive {controller,C}->C after ?WAIT->exit(start_timeout) end,
    Ac=whereis(?PRIVATE),
    Ref=monitor(process,Ac),
    Pid!done,
    {down(Pid,Link),down(Ac,Ref),whereis(?PRIVATE)};
check(eager,[])->
    {ok,Sup}=supervisor:start_link(kernel,safe),
    remember(eager,Sup),
    ok;
check(children,[Label])->
    [{Id,Pid=:=whereis(Id),Type,Modules}||
        {Id,Pid,Type,Modules}<-supervisor:which_children(pid(Label)),
        Id=:=?SUP orelse Id=:=?SERVER];
check(registry,[])->
    Server=whereis(?SERVER),
    {is_pid(Server),is_pid(whereis(?SUP)),
     [ets:info(T,owner)=:=Server||T<-[disk_log_names,disk_log_pids]]};
check(restart_registry,[])->
    Sup=pid(eager),
    Server=whereis(?SERVER),
    Ref=monitor(process,Server),
    Stop=supervisor:terminate_child(Sup,?SERVER),
    Reason=down(Server,Ref),
    undefined=whereis(?SERVER),
    {ok,New}=supervisor:restart_child(Sup,?SERVER),
    {Stop,Reason,New=/=Server,New=:=whereis(?SERVER),New=:=ets:info(disk_log_names,owner)};
check(stop_eager,[])->
    Sup=pid(eager),
    Worker=?SERVER:get_log_pid(eager),
    Ref=monitor(process,Worker),
    Stopped=gen_server:stop(Sup,shutdown,?WAIT),
    Reason=down(Worker,Ref),
    receive {'EXIT',Sup,shutdown}->ok after ?WAIT->exit(shutdown_timeout) end,
    {Stopped,Reason,whereis(?SUP),whereis(?SERVER)};
check(log_info,[])->
    Info=?LOG:info(?NAME),
    [{Key,proplists:get_value(Key,Info)}||Key<-[name,owners,users,status,mode,format]];
check(suspend,[])->
    Worker=remember(worker,?SERVER:get_log_pid(?NAME)),
    put(worker_ref,monitor(process,Worker)),
    sys:suspend(Worker);
check(pending,[Label,Options,Count])->
    Parent=self(),
    {Pid,Ref}=spawn_monitor(fun()->
        Parent!{self(),opened,?LOG:open(Options)},
        owner(Parent)
    end),
    remember(Label,Pid),
    put({ref,Label},Ref),
    pending(pid(worker),Count,erlang:monotonic_time(millisecond)+?WAIT);
check(resume,[])->sys:resume(pid(worker));
check(opened,[Label])->
    Pid=pid(Label),
    receive {Pid,opened,Result}->Result after ?WAIT->exit({opening,Label}) end;
check(block,[Label])->
    Pid=pid(Label),
    Pid!block,
    receive {Pid,blocked,Result}->Result after ?WAIT->exit(block_timeout) end;
check(finish,[Label,Reason])->
    Pid=pid(Label),
    Pid!{stop,Reason},
    down(Pid,get({ref,Label}));
check(closed,[])->
    Why=down(pid(worker),get(worker_ref)),
    await_cleanup(erlang:monotonic_time(millisecond)+?WAIT),
    Why.

await_cleanup(End)->
    case ?SERVER:get_log_pid(?NAME) of
        undefined->ok;
        _->
            true=erlang:monotonic_time(millisecond)<End,
            receive after 1->await_cleanup(End) end
    end.

owner(Parent)->
    receive
        block->
            Parent!{self(),blocked,?LOG:block(?NAME,true)},
            owner(Parent);
        {stop,Reason}->exit(Reason)
    after ?WAIT->exit(abandoned_owner) end.

down(Pid,Ref)->
    receive {'DOWN',Ref,process,Pid,Reason}->Reason
    after ?WAIT->exit(down_timeout) end.

pending(Worker,Count,End)->
    case sys:get_state(?SERVER) of
        {state,[{pending,?NAME,Worker,{open,_},{First,_},true,Clients}]}
            when length(Clients)=:=Count->
            {First,[Pid||{{open,_},{Pid,_}}<-Clients]};
        State ->
            case erlang:monotonic_time(millisecond)<End of
                true->receive after 1->pending(Worker,Count,End) end;
                false->exit({pending_timeout,Count,State})
            end
    end.
