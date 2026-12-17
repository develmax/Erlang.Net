{module, routed_maps}.  %% version = 0

{exports, [{handle,1},{module_info,0},{module_info,1}]}.

{attributes, []}.

{labels, 14}.


{function, handle, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2395/next-probe/routed_maps.erl",
                     3}]}.
    {func_info,{atom,routed_maps},{atom,handle},1}.
  {label,2}.
    {test,is_map,{f,6},[{x,0}]}.
    {test,has_map_fields,{f,6},{x,0},{list,[{atom,body}]}}.
    {get_map_elements,{f,6},
                      {tr,{x,0},{t_map,any,any}},
                      {list,[{atom,info},{x,1}]}}.
    {test,is_map,{f,6},[{x,1}]}.
    {test,has_map_fields,{f,6},{x,1},{list,[{atom,stamp}]}}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{atom,routed_maps_target},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2395/next-probe/routed_maps.erl",
                     4}]}.
    {call_ext,1,{extfunc,erlang,whereis,1}}.
    {test,is_eq_exact,{f,5},[{x,0},{atom,undefined}]}.
    {get_map_elements,{f,3},
                      {tr,{y,0},{t_map,any,any}},
                      {list,[{atom,skip},{x,0}]}}.
    {select_val,{x,0},{f,7},{list,[{atom,false},{f,3},{atom,true},{f,4}]}}.
  {label,3}.
    {init_yregs,{list,[{y,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2395/next-probe/routed_maps.erl",
                     8}]}.
    {call_ext,0,{extfunc,os,type,0}}.
    {put_map_assoc,{f,0},{literal,#{}},{x,0},1,{list,[{atom,stamp},{x,0}]}}.
    {put_map_assoc,{f,0},
                   {literal,#{}},
                   {x,1},
                   1,
                   {list,[{atom,body},
                          {literal,{missing,receiver}},
                          {atom,info},
                          {x,0},
                          {atom,kind},
                          {atom,absent}]}}.
    {move,{atom,local},{x,0}}.
    {call,2,{f,9}}. % deliver/2
  {label,4}.
    {move,{y,1},{x,1}}.
    {move,{atom,local},{x,0}}.
    {call_last,2,{f,9},2}. % deliver/2
  {label,5}.
    {test_heap,3,0}.
    {put_tuple2,{x,1},{list,[{atom,event},{y,1}]}}.
    {move,{atom,routed_maps_target},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2395/next-probe/routed_maps.erl",
                     14}]}.
    send.
    {deallocate,2}.
    return.
  {label,6}.
    {move,{atom,ignored},{x,0}}.
    return.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2395/next-probe/routed_maps.erl",
                     6}]}.
    {case_end,{x,0}}.


{function, deliver, 2, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2395/next-probe/routed_maps.erl",
                     17}]}.
    {func_info,{atom,routed_maps},{atom,deliver},2}.
  {label,9}.
    {'%',{var_info,{x,0},[{type,{t_atom,[local]}}]}}.
    {'%',{var_info,{x,1},[{type,{t_map,any,any}}]}}.
    {allocate_heap,0,3,2}.
    {bif,self,{f,0},[],{x,0}}.
    {put_tuple2,{x,1},{list,[{atom,local},{x,1}]}}.
    send.
    {deallocate,0}.
    return.


{function, module_info, 0, 11}.
  {label,10}.
    {line,[]}.
    {func_info,{atom,routed_maps},{atom,module_info},0}.
  {label,11}.
    {move,{atom,routed_maps},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 13}.
  {label,12}.
    {line,[]}.
    {func_info,{atom,routed_maps},{atom,module_info},1}.
  {label,13}.
    {move,{x,0},{x,1}}.
    {move,{atom,routed_maps},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
