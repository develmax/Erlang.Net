{module, dual_marker}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,2}]}.

{attributes, []}.

{labels, 12}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2429/next-probe/dual_marker.erl",
                     3}]}.
    {func_info,{atom,dual_marker},{atom,run},2}.
  {label,2}.
    {allocate,4,2}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{x,1},{y,2}}.
    {move,{x,0},{y,3}}.
    {call_ext,0,{extfunc,erlang,make_ref,0}}.
    {recv_marker_reserve,{y,1}}.
    {move,{x,0},{y,0}}.
    {move,{y,3},{x,1}}.
    {move,{atom,process},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2429/next-probe/dual_marker.erl",
                     5}]}.
    {call_ext,2,{extfunc,erlang,monitor,2}}.
    {test_heap,4,1}.
    {bif,self,{f,0},[],{x,1}}.
    {put_tuple2,{x,1},{list,[{y,2},{y,0},{x,1}]}}.
    {recv_marker_bind,{y,1},{x,0}}.
    {swap,{y,3},{x,0}}.
    {init_yregs,{list,[{y,1},{y,2}]}}.
    {line,[{location,"artifacts/beam-local/part-2429/next-probe/dual_marker.erl",
                     6}]}.
    send.
  {label,3}.
    {loop_rec,{f,7},{x,0}}.
    {test,is_tuple,{f,6},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,6},
                        {list,[2,{f,5},5,{f,4}]}}.
  {label,4}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {test,is_eq_exact,{f,6},[{x,1},{atom,'DOWN'}]}.
    {test,is_eq_exact,{f,6},[{x,0},{atom,process}]}.
    {test,is_eq_exact,{f,6},[{x,2},{tr,{y,3},reference}]}.
    {recv_marker_clear,{y,3}}.
    remove_message.
    {move,{atom,unavailable},{x,0}}.
    {deallocate,4}.
    return.
  {label,5}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,6},[{x,1},{tr,{y,0},reference}]}.
    {move,{x,0},{y,2}}.
    remove_message.
    {move,{literal,[flush]},{x,1}}.
    {trim,2,2}.
    {move,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2429/next-probe/dual_marker.erl",
                     10}]}.
    {call_ext,2,{extfunc,erlang,demonitor,2}}.
    {recv_marker_clear,{y,1}}.
    {get_tuple_element,{y,0},1,{x,0}}.
    {deallocate,2}.
    return.
  {label,6}.
    {loop_rec_end,{f,3}}.
  {label,7}.
    {wait,{f,3}}.


{function, module_info, 0, 9}.
  {label,8}.
    {line,[]}.
    {func_info,{atom,dual_marker},{atom,module_info},0}.
  {label,9}.
    {move,{atom,dual_marker},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 11}.
  {label,10}.
    {line,[]}.
    {func_info,{atom,dual_marker},{atom,module_info},1}.
  {label,11}.
    {move,{x,0},{x,1}}.
    {move,{atom,dual_marker},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
