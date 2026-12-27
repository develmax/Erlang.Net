#!/usr/bin/env escript
-mode(compile).

main([Dir,Path]) ->
    {module,proc_policy}=code:load_abs(filename:join(Dir,"proc_policy")),
    Input=cases(erlang:system_info(schedulers)),
    Rows=[{Case,run(Case)} || Case <- Input],
    ok=file:write_file(Path,term_to_binary(Rows)),
    io:format("ok otp rows=~B success=~B stacks=~B~n",
              [length(Rows),length([ok||{_,V}<-Rows,element(1,V)=:=ready]),
               length([error||{_,{exception,_,_,_}}<-Rows])]).

run(Case) ->
    Parent=self(),
    {P,M}=spawn_monitor(fun() -> Parent ! {done,self(),run_one(Case)} end),
    receive
        {done,P,V} -> receive {'DOWN',M,process,P,normal} -> V after 5000 -> error(missing) end;
        {'DOWN',M,process,P,Reason} -> error({Case,Reason})
    after 10000 -> error({pending,Case})
    end.
run_one({Label,F,Arity,Opt}) ->
    process_flag(trap_exit,true),
    Parent=case Label of
               'parent.anon' -> self();
               _ -> true=register(proc_parent,self()),proc_parent
           end,
    Ancestors=case Label of
                  'parent.ancestor-atom' -> not_a_list;
                  'parent.ancestor-improper' -> [older|tail];
                  _ -> [older,oldest]
              end,
    put('$ancestors',Ancestors),
    Restore=setup(Label),
    try
        Args=args(Label,F,Arity,Opt),
        try apply(proc_lib,F,Args) of
            R -> protocol(F,R,Parent)
        catch C:R:S ->
            Frames=lists:takewhile(fun({Mod,_,_,_})->Mod=/=?MODULE end,S),
            true=Frames=/=[],
            {exception,C,R,[frame(Frame,Args) || Frame<-Frames]}
        end
    after
        lists:foreach(fun({Key,Value})->erlang:system_flag(Key,Value) end,Restore)
    end.

frame({M,F,A,Data},Args) when A=:=Args -> {M,F,original_arguments,Data};
frame(Frame,_) -> Frame.

args('shape.extra',F,N,_) when F=:=spawn; F=:=spawn_link ->
    case N of 1->[42];2->[node(),42];3->[42,worker,[]];4->[node(),42,worker,[]] end;
args('shape.extra',_,3,_) -> [42,init,[]];
args('shape.extra',_,4,_) -> [42,init,[],5000];
args('shape.bad-fun',_,2,O) -> [42,O];
args('shape.bad-fun',_,3,O) -> [node(),42,O];
args('shape.invalid-node',_,3,O) -> [42,fun proc_policy:worker/0,O];
args('shape.invalid-node',_,5,O) -> [42,proc_policy,worker,[],O];
args('shape.bad-module',_,4,O) -> [42,worker,[],O];
args('shape.bad-function',_,4,O) -> [proc_policy,42,[],O];
args('shape.arguments-atom',_,4,O) -> [proc_policy,worker,bad,O];
args('shape.bad-module',spawn_opt,5,O) -> [node(),42,worker,[],O];
args('shape.bad-function',spawn_opt,5,O) -> [node(),proc_policy,42,[],O];
args('shape.arguments-atom',spawn_opt,5,O) -> [node(),proc_policy,worker,bad,O];
args('shape.bad-module',_,5,O) -> [42,init,[],5000,O];
args('shape.bad-function',_,5,O) -> [proc_policy,42,[],5000,O];
args('shape.arguments-atom',_,5,O) -> [proc_policy,init,bad,5000,O];
args(_,spawn_opt,2,O) -> [fun proc_policy:worker/0,O];
args(_,spawn_opt,3,O) -> [node(),fun proc_policy:worker/0,O];
args(_,spawn_opt,4,O) -> [proc_policy,worker,[],O];
args(_,spawn_opt,5,O) -> [node(),proc_policy,worker,[],O];
args(_,_,5,O) -> [proc_policy,init,[],5000,O].

setup('defaults.parent') ->
    process_flag(priority,low),
    process_flag(min_heap_size,2000),
    process_flag(min_bin_vheap_size,200000),
    process_flag(message_queue_data,off_heap),
    process_flag(max_heap_size,#{size=>0,kill=>false,error_logger=>false,include_shared_binaries=>true}),
    process_flag(fullsweep_after,6),
    process_flag(async_dist,true), [];
setup('defaults.queue') -> process_flag(message_queue_data,off_heap),[];
setup('defaults.heap') -> change(min_heap_size,2000);
setup('defaults.binary') -> change(min_bin_vheap_size,200000);
setup('defaults.max') -> change(max_heap_size,#{size=>200000,kill=>false,error_logger=>false,include_shared_binaries=>true});
setup('defaults.sweep') -> change(fullsweep_after,17);
setup('defaults.minimum-conflict') -> change(min_heap_size,2000);
setup('defaults.maximum-conflict') -> change(max_heap_size,#{size=>3000,error_logger=>false});
setup('defaults.max-partial') -> change(max_heap_size,#{size=>0,kill=>false,error_logger=>false,include_shared_binaries=>true});
setup(_) -> [].

change(Key,Value) -> [{Key,erlang:system_flag(Key,Value)}].


protocol(spawn_opt,{P,Ref},Parent) when is_pid(P) -> capture(P,Ref,monitored,Parent);
protocol(spawn_opt,P,Parent) when is_pid(P) -> capture(P,none,plain,Parent);
protocol(start_monitor,{{ok,P},Ref},Parent) -> capture(P,Ref,monitored,Parent);
protocol(_, {ok,P},Parent) when is_pid(P) -> capture(P,none,plain,Parent);
protocol(F,R,_) -> error({startup,F,R}).

capture(P,Ref,Type,Parent) ->
    {S,A,Inherited,Initial}=
        receive {ready,P,B,D,[Ancestor|Rest],Call} when Ancestor=:=Parent -> {B,D,Rest,Call}
        after 5000 -> error(no_child) end,
    Snapshot=process_info(P,[priority,message_queue_data,min_heap_size,min_bin_vheap_size,
                             max_heap_size,fullsweep_after,initial_call,priority_messages,heap_size,
                             garbage_collection_info,links,monitored_by,parent,label]),
    {Flags,[{garbage_collection_info,GC},{links,Links},{monitored_by,Monitors},{parent,ActualParent},{label,Label}]}=lists:split(9,Snapshot),
    ActualParent=self(),
    Physical={proplists:get_value(heap_block_size,GC),proplists:get_value(bin_vheap_block_size,GC),
              proplists:get_value(bin_old_vheap_block_size,GC)},
    Link=Links=:=[self()],
    Monitor=Monitors=:=[self()],
    true=(Link orelse Links=:=[]),
    true=(Monitor orelse Monitors=:=[]),
    {priority_messages,Priority}=process_info(self(),priority_messages),
    Initial=proc_lib:translate_initial_call(P),
    Declared=proc_lib:initial_call(P),
    Label=proc_lib:get_label(P),
    Alias=case Monitor of true->erlang:unalias(Ref); false->false end,
    Watch=case Monitor of true->Ref; false->monitor(process,P) end,
    P ! stop,
    Down=receive {Tag,Watch,process,P,normal} -> Tag after 5000 -> error(missing_down) end,
    case Link of
        true -> receive {'EXIT',P,normal}->ok after 5000->error(missing_exit) end;
        false -> ok
    end,
    {messages,[]}=process_info(self(),messages),
    {priority_messages,false}=process_info(self(),priority_messages),
    {ready,Type,S,A,Flags,Physical,{Link,Monitor,Priority,Alias},Down,{Inherited,Initial,Declared,Label}}.

cases(Last) ->
    Standard=[
        {'options-valid.empty',[]},
        {'options-valid.priority-max',[{priority,max}]},
        {'options-valid.priority-high',[{priority,high}]},
        {'options-valid.priority-normal',[{priority,normal}]},
        {'options-valid.priority-low',[{priority,low}]},
        {'options-valid.scheduler-zero',[{scheduler,0}]},
        {'options-valid.scheduler-first',[{scheduler,1}]},
        {'options-valid.scheduler-last',[{scheduler,Last}]},
        {'options-valid.fullsweep-zero',[{fullsweep_after,0}]},
        {'options-valid.fullsweep-u16max',[{fullsweep_after,65535}]},
        {'options-valid.fullsweep-u16-wrap',[{fullsweep_after,65536}]},
        {'options-valid.queue-on',[{message_queue_data,on_heap}]},
        {'options-valid.queue-off',[{message_queue_data,off_heap}]},
        {'options-valid.async-true',[{async_dist,true}]},
        {'options-valid.async-false',[{async_dist,false}]},
        {'options-valid.link-atom',[link]},
        {'options-valid.link-empty',[{link,[]}]},
        {'options-valid.link-priority',[{link,[priority]}]},
        {'options-valid.monitor-atom',[monitor]},
        {'options-valid.monitor-empty',[{monitor,[]}]},
        {'options-valid.monitor-priority',[{monitor,[priority]}]},
        {'options-valid.monitor-tag',[{monitor,[{tag,{custom,7}}]}]},
        {'options-valid.monitor-alias-explicit',[{monitor,[{alias,explicit_unalias}]}]},
        {'options-valid.monitor-alias-demonitor',[{monitor,[{alias,demonitor}]}]},
        {'options-valid.monitor-alias-reply',[{monitor,[{alias,reply_demonitor}]}]},
        {'options-valid.monitor-link',[monitor,link]},
        {'options-valid.priority-last',[{priority,low},{priority,high}]},
        {'options-valid.monitor-atom-resets-tuple',[{monitor,[priority,{tag,custom}]},monitor]},
        {'options-valid.monitor-tuple-last',[monitor,{monitor,[priority,{tag,custom}]}]},
        {'options-valid.link-atom-after-tuple',[{link,[priority]},link]},
        {'options-valid.link-empty-after-priority',[{link,[priority]},{link,[]}]},
        {'options-valid.queue-last',[{message_queue_data,on_heap},{message_queue_data,off_heap}]},
        {'options-valid.scheduler-duplicate',[{scheduler,0},{scheduler,Last}]},
        {'options-valid.async-toggle',[{async_dist,true},{async_dist,false}]},
        {'resource-policy.heap-zero',[{min_heap_size,0}]},
        {'resource-policy.heap-below-default',[{min_heap_size,232}]},
        {'resource-policy.heap-exact-default',[{min_heap_size,233}]},
        {'resource-policy.heap-between-classes',[{min_heap_size,234}]},
        {'resource-policy.bin-zero',[{min_bin_vheap_size,0}]},
        {'resource-policy.bin-between-classes',[{min_bin_vheap_size,46423}]},
        {'resource-policy.max-disabled',[{max_heap_size,0}]},
        {'resource-policy.max-map-defaults',[{max_heap_size,#{size=>0}}]},
        {'resource-policy.max-all-flags',[{max_heap_size,#{size=>100000,kill=>false,error_logger=>false,include_shared_binaries=>true}}]},
        {'resource-policy.max-extra-key',[{max_heap_size,#{size=>0,extra=>retained_input}}]},
        {'resource-policy.max-min-equal',[{min_heap_size,4185},{max_heap_size,4185}]},
        {'resource-policy.max-min-below',[{min_heap_size,4185},{max_heap_size,4184}]},
        {'resource-policy.max-before-min',[{max_heap_size,4184},{min_heap_size,4185}]},
        {'resource-policy.min-last-wins',[{min_heap_size,4186},{min_heap_size,0}]},
        {'resource-policy.max-last-wins',[{max_heap_size,4185},{max_heap_size,0}]},
        {'resource-policy.sweep-with-heap',[{fullsweep_after,0},{min_heap_size,4185}]},
        {'options-invalid.options-atom',bad},
        {'options-invalid.options-improper',[link|bad]},
        {'options-invalid.options-empty-tuple',[{}]},
        {'options-invalid.options-tuple3',[{priority,low,extra}]},
        {'options-invalid.options-nonoption',[42]},
        {'options-invalid.unknown-option',[unknown]},
        {'options-invalid.priority-bad',[{priority,bad}]},
        {'options-invalid.priority-sticky',[{priority,bad},{priority,normal}]},
        {'options-invalid.scheduler-negative',[{scheduler,-1}]},
        {'options-invalid.scheduler-past',[{scheduler,Last+1}]},
        {'options-invalid.scheduler-bignum',[{scheduler,576460752303423488}]},
        {'options-invalid.heap-negative',[{min_heap_size,-1}]},
        {'options-invalid.heap-noninteger',[{min_heap_size,bad}]},
        {'options-invalid.heap-bignum',[{min_heap_size,576460752303423488}]},
        {'options-invalid.bin-negative',[{min_bin_vheap_size,-1}]},
        {'options-invalid.bin-bignum',[{min_bin_vheap_size,576460752303423488}]},
        {'options-invalid.max-negative',[{max_heap_size,-1}]},
        {'options-invalid.max-missing-size',[{max_heap_size,#{}}]},
        {'options-invalid.max-bad-size',[{max_heap_size,#{size=>bad}}]},
        {'options-invalid.max-kill-bad',[{max_heap_size,#{size=>0,kill=>1}}]},
        {'options-invalid.max-log-bad',[{max_heap_size,#{size=>0,error_logger=>bad}}]},
        {'options-invalid.max-shared-bad',[{max_heap_size,#{size=>0,include_shared_binaries=>0}}]},
        {'options-invalid.fullsweep-negative',[{fullsweep_after,-1}]},
        {'options-invalid.fullsweep-bignum',[{fullsweep_after,576460752303423488}]},
        {'options-invalid.queue-bad',[{message_queue_data,bad}]},
        {'options-invalid.async-bad',[{async_dist,bad}]},
        {'options-invalid.link-bad-flags',[{link,[bad]}]},
        {'options-invalid.monitor-bad-flags',[{monitor,[bad]}]},
        {'options-invalid.monitor-improper',[{monitor,[priority|bad]}]},
        {'options-invalid.sticky-resource',[{min_heap_size,-1},{min_heap_size,0}]},
        {'options-invalid.improper-overrides-badopt',[{min_heap_size,-1}|bad]},
        {'options-invalid.reply-on-sync',[{reply,yes}]},
        {'options-invalid.reply-tag-on-sync',[{reply_tag,custom}]},
        {'extra.max-reset',[{max_heap_size,#{size=>200000,kill=>false,error_logger=>false}},{max_heap_size,200000}]},
        {'extra.max-late-valid',[{max_heap_size,100},{max_heap_size,200000}]},
        {'extra.min-bin-duplicate',[{min_bin_vheap_size,100000},{min_bin_vheap_size,0}]},
        {'extra.min-invalid-max-sticky',[{max_heap_size,#{size=>0,kill=>bad}},{max_heap_size,0}]},
        {'extra.sweep-large',[{fullsweep_after,65537}]},
        {'extra.max-vs-rounded',[{min_heap_size,234},{max_heap_size,235}]},
        {'extra.valid-pair',[{min_heap_size,10000},{min_bin_vheap_size,100000},{fullsweep_after,12},
                             {max_heap_size,300000},{priority,high},{scheduler,Last},
                             {message_queue_data,off_heap},{async_dist,true},monitor,link]},
        {'defaults.parent',[]},
        {'defaults.queue',[]},
        {'defaults.heap',[]},
        {'defaults.binary',[]},
        {'defaults.max',[]},
        {'defaults.sweep',[]},
        {'defaults.minimum-conflict',[{max_heap_size,1000}]},
        {'defaults.maximum-conflict',[{min_heap_size,4000}]},
        {'defaults.max-partial',[{max_heap_size,#{size=>100000,error_logger=>true}}]}
,
        {'vheap.vm-min',[{min_bin_vheap_size,46423},{min_heap_size,0}]},
        {'vheap.priority-normal',[{min_bin_vheap_size,46423},{priority,normal}]},
        {'vheap.priority-high',[{min_bin_vheap_size,46423},{priority,high}]},
        {'vheap.sweep-max',[{min_bin_vheap_size,46423},{fullsweep_after,65535}]},
        {'vheap.sweep-zero',[{min_bin_vheap_size,46423},{fullsweep_after,0}]},
        {'vheap.max-zero',[{min_bin_vheap_size,46423},{max_heap_size,0}]},
        {'vheap.max-map',[{min_bin_vheap_size,46423},{max_heap_size,#{size=>100000}}]},
        {'vheap.scheduler-default',[{min_bin_vheap_size,46423},{scheduler,0}]},
        {'vheap.scheduler-last',[{min_bin_vheap_size,46423},{scheduler,Last}]},
        {'vheap.queue-on',[{min_bin_vheap_size,46423},{message_queue_data,on_heap}]},
        {'vheap.queue-off',[{min_bin_vheap_size,46423},{message_queue_data,off_heap}]},
        {'vheap.async',[{min_bin_vheap_size,46423},{async_dist,true}]},
        {'vheap.link',[{min_bin_vheap_size,46423},link]},
        {'vheap.monitor',[{min_bin_vheap_size,46423},monitor]},
        {'vheap.priority-monitor',[{min_bin_vheap_size,46423},{monitor,[priority]}]},
        {'vheap.second-bin',[{min_bin_vheap_size,46423},{min_bin_vheap_size,100000}]},
        {'vheap.negative-bin',[{min_bin_vheap_size,46423},{min_bin_vheap_size,-1}]},
        {'parent.anon',[]},
        {'parent.ancestor-atom',[]},
        {'parent.ancestor-improper',[]},
        {'startup.monitor-tuple3',[{monitor,[],extra}]},
        {'startup.improper',[bad|tail]},
        {'startup.forbidden-improper',[monitor|tail]}
    ],
    Targets=[{spawn_opt,A}||A<-[2,3,4,5]] ++ [{F,5}||F<-[start,start_link,start_monitor]],
    [{Id,F,N,Opts} || {Id,Opts}<-Standard,{F,N}<-Targets] ++
    [{Id,F,N,O} || Id<-['shape.bad-module','shape.bad-function','shape.arguments-atom'],
                   {F,N}<-Targets,N>=4,O<-[[],[bad]]] ++
    [{Id,spawn_opt,N,O} || {Id,N}<-[{'shape.bad-fun',2},{'shape.bad-fun',3},
                                    {'shape.invalid-node',3},{'shape.invalid-node',5}],O<-[[],[bad]]] ++
    [{'shape.extra',F,N,[]} || F<-[spawn,spawn_link], N<-[1,2,3,4]] ++
    [{'shape.extra',F,N,[]} || F<-[start,start_link,start_monitor], N<-[3,4]].
