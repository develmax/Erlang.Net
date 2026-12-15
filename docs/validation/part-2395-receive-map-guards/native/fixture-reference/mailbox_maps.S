{module, mailbox_maps}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,0}]}.

{attributes, []}.

{labels, 21}.


{function, run, 0, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2394/next-probe/mailbox_maps.erl",
                     3}]}.
    {func_info,{atom,mailbox_maps},{atom,run},0}.
  {label,2}.
    {move,nil,{x,1}}.
    {move,{atom,plain},{x,0}}.
    {call_only,2,{f,4}}. % scan/2


{function, scan, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2394/next-probe/mailbox_maps.erl",
                     4}]}.
    {func_info,{atom,mailbox_maps},{atom,scan},2}.
  {label,4}.
    {'%',{var_info,{x,0},[{type,{t_atom,[changed,plain]}}]}}.
    {'%',{var_info,{x,1},[{type,{t_list,{t_map,any,any},nil}}]}}.
    {allocate,3,2}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
  {label,5}.
    {loop_rec,{f,10},{x,0}}.
    {test,is_tuple,{f,7},[{x,0}]}.
    {test,is_tagged_tuple,
          {f,9},
          [{tr,{x,0},{t_tuple,0,false,#{}}},2,{atom,event}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_map,{f,9},[{x,0}]}.
    {get_map_elements,{f,9},
                      {tr,{x,0},{t_map,any,any}},
                      {list,[{atom,data},{x,1}]}}.
    {test,is_map,{f,9},[{x,1}]}.
    {get_map_elements,{f,6},
                      {tr,{x,1},{t_map,any,any}},
                      {list,[{atom,attr},{x,2}]}}.
    {test,is_map,{f,6},[{x,2}]}.
    {get_map_elements,{f,6},
                      {tr,{x,2},{t_map,any,any}},
                      {list,[{atom,name},{x,2},{atom,kind},{x,3}]}}.
    {test,is_eq_exact,{f,6},[{x,3},{atom,event}]}.
    {test,is_ne_exact,{f,6},[{x,2},{atom,skip}]}.
    {move,{x,0},{x,1}}.
    remove_message.
    {move,{y,1},{x,0}}.
    {trim,2,1}.
    {line,[{location,"artifacts/beam-local/part-2394/next-probe/mailbox_maps.erl",
                     14}]}.
    {call,2,{f,14}}. % store/2
    {'%',{var_info,{x,0},[{type,{t_cons,{t_map,any,any},nil}}]}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,4},1}. % scan/2
  {label,6}.
    {test,has_map_fields,{f,9},{x,1},{list,[{atom,stamp}]}}.
    {test,has_map_fields,{f,9},{x,0},{list,[{atom,value}]}}.
    {move,{x,0},{y,0}}.
    remove_message.
    {move,{x,0},{x,1}}.
    {move,{y,2},{x,0}}.
    {move,{y,0},{y,2}}.
    {trim,1,2}.
    {line,[{location,"artifacts/beam-local/part-2394/next-probe/mailbox_maps.erl",
                     16}]}.
    {call,2,{f,12}}. % handle/2
    {'%',{var_info,{x,0},[{type,{t_atom,[changed]}}]}}.
    {move,{y,1},{x,1}}.
    {move,{y,0},{x,0}}.
    {trim,2,0}.
    {line,[{location,"artifacts/beam-local/part-2394/next-probe/mailbox_maps.erl",
                     17}]}.
    {call,2,{f,14}}. % store/2
    {'%',{var_info,{x,0},[{type,{t_cons,{t_map,any,any},nil}}]}}.
    {move,{x,0},{x,1}}.
    {move,{atom,changed},{x,0}}.
    {call_last,2,{f,4},0}. % scan/2
  {label,7}.
    {test,is_eq_exact,{f,9},[{x,0},{atom,finish}]}.
    remove_message.
    {init_yregs,{list,[{y,2}]}}.
    {move,{atom,probe},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2394/next-probe/mailbox_maps.erl",
                     7}]}.
    {call_ext,1,{extfunc,application,get_env,1}}.
    {test,is_tagged_tuple,{f,8},[{x,0},2,{atom,ok}]}.
    {move,{y,1},{x,0}}.
    {init_yregs,{list,[{y,1}]}}.
    {line,[{location,"artifacts/beam-local/part-2394/next-probe/mailbox_maps.erl",
                     8}]}.
    {call,1,{f,16}}. % replay/1
  {label,8}.
    {move,{atom,init},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2394/next-probe/mailbox_maps.erl",
                     11}]}.
    {call_ext,1,{extfunc,erlang,whereis,1}}.
    {call_ext,1,{extfunc,erlang,unlink,1}}.
    {move,{atom,done},{x,0}}.
    {deallocate,3}.
    return.
  {label,9}.
    remove_message.
    {move,{y,1},{x,1}}.
    {move,{y,2},{x,0}}.
    {call_last,2,{f,4},3}. % scan/2
  {label,10}.
    {wait,{f,5}}.


{function, handle, 2, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2394/next-probe/mailbox_maps.erl",
                     20}]}.
    {func_info,{atom,mailbox_maps},{atom,handle},2}.
  {label,12}.
    {'%',{var_info,{x,0},[{type,{t_atom,[changed,plain]}}]}}.
    {'%',{var_info,{x,1},[{type,{t_map,any,any}}]}}.
    {allocate_heap,0,3,2}.
    {put_tuple2,{x,1},{list,[{x,0},{x,1}]}}.
    {move,{atom,handled},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{atom,changed},{x,0}}.
    {deallocate,0}.
    return.


{function, store, 2, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2394/next-probe/mailbox_maps.erl",
                     21}]}.
    {func_info,{atom,mailbox_maps},{atom,store},2}.
  {label,14}.
    {'%',{var_info,{x,0},[{type,{t_list,{t_map,any,any},nil}}]}}.
    {'%',{var_info,{x,1},[{type,{t_map,any,any}}]}}.
    {allocate_heap,2,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {put_list,{x,1},{x,0},{x,1}}.
    {move,{atom,added},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,2,0}.
    {put_list,{y,0},{y,1},{x,0}}.
    {deallocate,2}.
    return.


{function, replay, 1, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2394/next-probe/mailbox_maps.erl",
                     22}]}.
    {func_info,{atom,mailbox_maps},{atom,replay},1}.
  {label,16}.
    {'%',{var_info,{x,0},[{type,{t_list,{t_map,any,any},nil}}]}}.
    {move,{x,0},{x,1}}.
    {move,{atom,replayed},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, module_info, 0, 18}.
  {label,17}.
    {line,[]}.
    {func_info,{atom,mailbox_maps},{atom,module_info},0}.
  {label,18}.
    {move,{atom,mailbox_maps},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 20}.
  {label,19}.
    {line,[]}.
    {func_info,{atom,mailbox_maps},{atom,module_info},1}.
  {label,20}.
    {move,{x,0},{x,1}}.
    {move,{atom,mailbox_maps},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
