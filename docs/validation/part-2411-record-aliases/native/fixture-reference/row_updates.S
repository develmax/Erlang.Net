{module, row_updates}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,2},{unsafe,2}]}.

{attributes, []}.

{labels, 21}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2410/rows-probe/row_updates.erl",
                     5}]}.
    {func_info,{atom,row_updates},{atom,run},2}.
  {label,2}.
    {test,is_tuple,{f,3},[{x,1}]}.
    {test,is_tagged_tuple,
          {f,1},
          [{tr,{x,1},{t_tuple,0,false,#{}}},2,{atom,ok}]}.
    {get_tuple_element,{x,1},1,{x,2}}.
    {test,is_tagged_tuple,{f,1},[{x,2},5,{atom,info}]}.
    {move,{x,2},{x,1}}.
    {call_only,2,{f,5}}. % assign/2
  {label,3}.
    {test,is_eq_exact,{f,1},[{x,1},{atom,empty}]}.
    {move,{literal,{info,idle,undefined,undefined,zero}},{x,1}}.
    {call_only,2,{f,5}}. % assign/2


{function, assign, 2, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2410/rows-probe/row_updates.erl",
                     7}]}.
    {func_info,{atom,row_updates},{atom,assign},2}.
  {label,5}.
    {'%',{var_info,{x,1},[{type,{t_tuple,5,true,#{1 => {t_atom,[info]}}}}]}}.
    {get_tuple_element,{x,1},2,{x,2}}.
    {test,is_eq_exact,{f,6},[{x,2},{atom,undefined}]}.
    {test_heap,6,2}.
    {update_record,{atom,reuse},
                   5,
                   {tr,{x,1},
                       {t_tuple,5,true,
                                #{1 => {t_atom,[info]},
                                  3 => {t_atom,[undefined]}}}},
                   {x,0},
                   {list,[3,{x,0}]}}.
    {call_only,1,{f,13}}. % forward/1
  {label,6}.
    {move,{x,1},{x,0}}.
    {call_only,1,{f,13}}. % forward/1


{function, unsafe, 2, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2410/rows-probe/row_updates.erl",
                     9}]}.
    {func_info,{atom,row_updates},{atom,unsafe},2}.
  {label,8}.
    {test,is_tagged_tuple,{f,9},[{x,1},5,{atom,info}]}.
    {get_tuple_element,{x,1},2,{x,2}}.
    {test,is_eq_exact,{f,9},[{x,2},{atom,undefined}]}.
    {test_heap,6,2}.
    {update_record,{atom,reuse},
                   5,
                   {tr,{x,1},
                       {t_tuple,5,true,
                                #{1 => {t_atom,[info]},
                                  3 => {t_atom,[undefined]}}}},
                   {x,0},
                   {list,[3,{x,0}]}}.
    {call_only,1,{f,11}}. % keep/1
  {label,9}.
    {move,{x,1},{x,0}}.
    {call_only,1,{f,11}}. % keep/1


{function, keep, 1, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2410/rows-probe/row_updates.erl",
                     11}]}.
    {func_info,{atom,row_updates},{atom,keep},1}.
  {label,11}.
    return.


{function, forward, 1, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2410/rows-probe/row_updates.erl",
                     12}]}.
    {func_info,{atom,row_updates},{atom,forward},1}.
  {label,13}.
    {'%',{var_info,{x,0},[{type,{t_tuple,5,true,#{1 => {t_atom,[info]}}}}]}}.
    {get_tuple_element,{x,0},4,{x,1}}.
    {test,is_eq_exact,{f,15},[{x,1},{atom,zero}]}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {get_tuple_element,{x,0},2,{x,1}}.
    {move,{atom,row_updates},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2410/rows-probe/row_updates.erl",
                     13}]}.
    {call_ext,2,{extfunc,ets,lookup,2}}.
    {test,is_nonempty_list,{f,14},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,2}}.
    {test,is_tagged_tuple,{f,16},[{x,1},4,{atom,hit}]}.
    {test,is_nil,{f,16},[{x,2}]}.
    {test_heap,6,2}.
    {get_tuple_element,{x,1},2,{x,0}}.
    {get_tuple_element,{x,1},3,{x,1}}.
    {update_record,{atom,copy},
                   5,
                   {tr,{y,0},
                       {t_tuple,5,true,
                                #{1 => {t_atom,[info]},5 => {t_atom,[zero]}}}},
                   {x,0},
                   {list,[4,{x,0},5,{x,1}]}}.
    {deallocate,1}.
    return.
  {label,14}.
    {test,is_nil,{f,16},[{x,0}]}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,15}.
    return.
  {label,16}.
    {case_end,{x,0}}.


{function, module_info, 0, 18}.
  {label,17}.
    {line,[]}.
    {func_info,{atom,row_updates},{atom,module_info},0}.
  {label,18}.
    {move,{atom,row_updates},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 20}.
  {label,19}.
    {line,[]}.
    {func_info,{atom,row_updates},{atom,module_info},1}.
  {label,20}.
    {move,{x,0},{x,1}}.
    {move,{atom,row_updates},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
