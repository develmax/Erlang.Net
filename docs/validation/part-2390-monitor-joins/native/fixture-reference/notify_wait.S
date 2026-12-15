{module, notify_wait}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,2}]}.

{attributes, []}.

{labels, 22}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2389/next-probe/notify_wait.erl",
                     3}]}.
    {func_info,{atom,notify_wait},{atom,run},2}.
  {label,2}.
    {test,is_pid,{f,1},[{x,0}]}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{x,2}}.
    {move,{x,0},{x,1}}.
    {move,{atom,live},{x,3}}.
    {move,{atom,open},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2389/next-probe/notify_wait.erl",
                     4}]}.
    {call,4,{f,4}}. % stage/4
    {'%',{var_info,{x,0},[{type,{t_atom,[dead,live]}}]}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{x,3}}.
    {move,{atom,close},{x,0}}.
    {call_last,4,{f,4},2}. % stage/4


{function, stage, 4, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2389/next-probe/notify_wait.erl",
                     6}]}.
    {func_info,{atom,notify_wait},{atom,stage},4}.
  {label,4}.
    {'%',{var_info,{x,0},[{type,{t_atom,[close,open]}}]}}.
    {'%',{var_info,{x,1},[{type,pid}]}}.
    {'%',{var_info,{x,3},[{type,{t_atom,[dead,live]}}]}}.
    {test,is_eq_exact,{f,5},[{tr,{x,3},{t_atom,[dead,live]}},{atom,dead}]}.
    {move,{atom,dead},{x,0}}.
    return.
  {label,5}.
    {test,is_eq_exact,{f,11},[{x,0},{atom,open}]}.
    {allocate_heap,4,3,3}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {put_tuple2,{x,1},{list,[{atom,first},{x,2}]}}.
    {move,{y,3},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2389/next-probe/notify_wait.erl",
                     8}]}.
    send.
    {recv_marker_reserve,{y,1}}.
    {move,{y,3},{x,1}}.
    {move,{atom,process},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2389/next-probe/notify_wait.erl",
                     9}]}.
    {call_ext,2,{extfunc,erlang,monitor,2}}.
    {move,{x,0},{y,0}}.
    {recv_marker_bind,{y,1},{x,0}}.
  {label,6}.
    {loop_rec,{f,10},{x,0}}.
    {test,is_tuple,{f,9},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,9},
                        {list,[2,{f,8},5,{f,7}]}}.
  {label,7}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {get_tuple_element,{x,0},2,{x,3}}.
    {get_tuple_element,{x,0},3,{x,0}}.
    {test,is_eq_exact,{f,9},[{x,1},{atom,'DOWN'}]}.
    {test,is_eq_exact,{f,9},[{x,3},{atom,process}]}.
    {test,is_eq_exact,{f,9},[{x,2},{tr,{y,0},reference}]}.
    {test,is_eq_exact,{f,9},[{x,0},{tr,{y,3},pid}]}.
    {jump,{f,14}}.
  {label,8}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_eq_exact,{f,9},[{x,1},{atom,ready}]}.
    {test,is_eq_exact,{f,9},[{x,0},{y,2}]}.
    remove_message.
    {move,{literal,[flush]},{x,1}}.
    {move,{y,0},{y,3}}.
    {trim,3,1}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2389/next-probe/notify_wait.erl",
                     12}]}.
    {call_ext,2,{extfunc,erlang,demonitor,2}}.
    {recv_marker_clear,{y,0}}.
    {move,{atom,live},{x,0}}.
    {deallocate,1}.
    return.
  {label,9}.
    {loop_rec_end,{f,6}}.
  {label,10}.
    {wait,{f,6}}.
  {label,11}.
    {allocate_heap,4,3,3}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {put_tuple2,{x,1},{list,[{atom,last},{x,2}]}}.
    {move,{y,3},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2389/next-probe/notify_wait.erl",
                     15}]}.
    send.
    {recv_marker_reserve,{y,1}}.
    {move,{y,3},{x,1}}.
    {move,{atom,process},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2389/next-probe/notify_wait.erl",
                     16}]}.
    {call_ext,2,{extfunc,erlang,monitor,2}}.
    {move,{x,0},{y,0}}.
    {recv_marker_bind,{y,1},{x,0}}.
  {label,12}.
    {loop_rec,{f,17},{x,0}}.
    {test,is_tuple,{f,16},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,16},
                        {list,[2,{f,15},5,{f,13}]}}.
  {label,13}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {get_tuple_element,{x,0},2,{x,3}}.
    {get_tuple_element,{x,0},3,{x,0}}.
    {test,is_eq_exact,{f,16},[{x,1},{atom,'DOWN'}]}.
    {test,is_eq_exact,{f,16},[{x,3},{atom,process}]}.
    {test,is_eq_exact,{f,16},[{x,2},{tr,{y,0},reference}]}.
    {test,is_eq_exact,{f,16},[{x,0},{tr,{y,3},pid}]}.
  {label,14}.
    {recv_marker_clear,{y,0}}.
    remove_message.
    {move,{atom,dead},{x,0}}.
    {deallocate,4}.
    return.
  {label,15}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_eq_exact,{f,16},[{x,1},{atom,finish}]}.
    {test,is_eq_exact,{f,16},[{x,0},{y,2}]}.
    remove_message.
    {move,{literal,[flush]},{x,1}}.
    {move,{y,0},{y,3}}.
    {trim,3,1}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2389/next-probe/notify_wait.erl",
                     19}]}.
    {call_ext,2,{extfunc,erlang,demonitor,2}}.
    {recv_marker_clear,{y,0}}.
    {move,{atom,live},{x,0}}.
    {deallocate,1}.
    return.
  {label,16}.
    {loop_rec_end,{f,12}}.
  {label,17}.
    {wait,{f,12}}.


{function, module_info, 0, 19}.
  {label,18}.
    {line,[]}.
    {func_info,{atom,notify_wait},{atom,module_info},0}.
  {label,19}.
    {move,{atom,notify_wait},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 21}.
  {label,20}.
    {line,[]}.
    {func_info,{atom,notify_wait},{atom,module_info},1}.
  {label,21}.
    {move,{x,0},{x,1}}.
    {move,{atom,notify_wait},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
