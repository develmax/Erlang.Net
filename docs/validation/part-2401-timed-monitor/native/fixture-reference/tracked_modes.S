{module, tracked_modes}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,1}]}.

{attributes, []}.

{labels, 32}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2400/next-probe/tracked_modes.erl",
                     3}]}.
    {func_info,{atom,tracked_modes},{atom,run},1}.
  {label,2}.
    {test,is_eq_exact,{f,3},[{x,0},{atom,direct}]}.
    {move,{atom,plain},{x,1}}.
    {move,{atom,local},{x,0}}.
    {call_only,2,{f,5}}. % handle/2
  {label,3}.
    {move,{x,0},{x,1}}.
    {move,{atom,remote},{x,0}}.
    {call_only,2,{f,5}}. % handle/2


{function, handle, 2, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2400/next-probe/tracked_modes.erl",
                     5}]}.
    {func_info,{atom,tracked_modes},{atom,handle},2}.
  {label,5}.
    {'%',{var_info,{x,0},[{type,{t_atom,[local,remote]}}]}}.
    {test,is_eq_exact,{f,15},[{x,0},{atom,remote}]}.
    {allocate_heap,5,{alloc,[{words,1},{floats,0},{funs,1}]},2}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{x,1},{y,3}}.
    {move,{x,0},{y,4}}.
    {make_fun3,{f,31},0,0,{x,0},{list,[{x,1}]}}.
    {'%',{var_info,{x,0},[{fun_type,{t_atom,[ok]}}]}}.
    {recv_marker_reserve,{y,2}}.
    {line,[{location,"artifacts/beam-local/part-2400/next-probe/tracked_modes.erl",
                     7}]}.
    {call_ext,1,{extfunc,erlang,spawn_monitor,1}}.
    {get_tuple_element,{x,0},1,{y,1}}.
    {move,{x,0},{y,0}}.
    {recv_marker_bind,{y,2},{y,1}}.
    {recv_marker_use,{y,1}}.
  {label,6}.
    {loop_rec,{f,9},{x,0}}.
    {test,is_tagged_tuple,{f,8},[{x,0},5,{atom,'DOWN'}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {get_tuple_element,{x,0},4,{x,0}}.
    {test,is_eq_exact,{f,7},[{x,0},{atom,normal}]}.
    {test,is_eq_exact,{f,8},[{x,1},{tr,{y,1},reference}]}.
    {jump,{f,11}}.
  {label,7}.
    {test,is_eq_exact,{f,8},[{x,1},{tr,{y,1},reference}]}.
    {recv_marker_clear,{y,1}}.
    remove_message.
    {move,{y,3},{x,0}}.
    {trim,4,1}.
    {line,[{location,"artifacts/beam-local/part-2400/next-probe/tracked_modes.erl",
                     10}]}.
    {call,1,{f,25}}. % record_result/1
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,8}.
    {loop_rec_end,{f,6}}.
  {label,9}.
    {wait_timeout,{f,6},{integer,250}}.
    timeout.
    {get_tuple_element,{y,0},0,{x,0}}.
    {move,{atom,kill},{x,1}}.
    {init_yregs,{list,[{y,0},{y,2}]}}.
    {line,[{location,"artifacts/beam-local/part-2400/next-probe/tracked_modes.erl",
                     12}]}.
    {call_ext,2,{extfunc,erlang,exit,2}}.
    {recv_marker_use,{y,1}}.
  {label,10}.
    {loop_rec,{f,14},{x,0}}.
    {test,is_tagged_tuple,{f,13},[{x,0},5,{atom,'DOWN'}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {get_tuple_element,{x,0},4,{x,0}}.
    {test,is_eq_exact,{f,12},[{x,0},{atom,normal}]}.
    {test,is_eq_exact,{f,13},[{x,1},{tr,{y,1},reference}]}.
  {label,11}.
    {recv_marker_clear,{y,1}}.
    remove_message.
    {move,{y,4},{x,0}}.
    {deallocate,5}.
    return.
  {label,12}.
    {test,is_eq_exact,{f,13},[{x,1},{tr,{y,1},reference}]}.
    {recv_marker_clear,{y,1}}.
    remove_message.
    {move,{y,3},{x,0}}.
    {trim,5,0}.
    {line,[{location,"artifacts/beam-local/part-2400/next-probe/tracked_modes.erl",
                     15}]}.
    {call,1,{f,25}}. % record_result/1
    {move,{atom,local},{x,0}}.
    {deallocate,0}.
    return.
  {label,13}.
    {loop_rec_end,{f,10}}.
  {label,14}.
    {wait,{f,10}}.
  {label,15}.
    {allocate,0,2}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2400/next-probe/tracked_modes.erl",
                     5}]}.
    {call,1,{f,25}}. % record_result/1
    {move,{atom,local},{x,0}}.
    {deallocate,0}.
    return.


{function, worker, 1, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2400/next-probe/tracked_modes.erl",
                     18}]}.
    {func_info,{atom,tracked_modes},{atom,worker},1}.
  {label,17}.
    {select_val,{x,0},
                {f,23},
                {list,[{atom,fail},{f,22},{atom,waiting},{f,18}]}}.
  {label,18}.
    {allocate,0,0}.
  {label,19}.
    {loop_rec,{f,21},{x,0}}.
    {test,is_eq_exact,{f,20},[{x,0},{atom,stop}]}.
    remove_message.
    {move,{atom,ok},{x,0}}.
    {deallocate,0}.
    return.
  {label,20}.
    {loop_rec_end,{f,19}}.
  {label,21}.
    {wait,{f,19}}.
  {label,22}.
    {move,{atom,gone},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2400/next-probe/tracked_modes.erl",
                     19}]}.
    {call_ext_only,1,{extfunc,erlang,exit,1}}.
  {label,23}.
    {move,{atom,ok},{x,0}}.
    return.


{function, record_result, 1, 25}.
  {label,24}.
    {line,[{location,"artifacts/beam-local/part-2400/next-probe/tracked_modes.erl",
                     21}]}.
    {func_info,{atom,tracked_modes},{atom,record_result},1}.
  {label,25}.
    {move,{x,0},{x,1}}.
    {move,{atom,recorded},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, module_info, 0, 27}.
  {label,26}.
    {line,[]}.
    {func_info,{atom,tracked_modes},{atom,module_info},0}.
  {label,27}.
    {move,{atom,tracked_modes},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 29}.
  {label,28}.
    {line,[]}.
    {func_info,{atom,tracked_modes},{atom,module_info},1}.
  {label,29}.
    {move,{x,0},{x,1}}.
    {move,{atom,tracked_modes},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-handle/2-fun-0-', 1, 31}.
  {label,30}.
    {line,[{location,"artifacts/beam-local/part-2400/next-probe/tracked_modes.erl",
                     7}]}.
    {func_info,{atom,tracked_modes},{atom,'-handle/2-fun-0-'},1}.
  {label,31}.
    {call_only,1,{f,17}}. % worker/1
