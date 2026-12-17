{module, projected_series}.  %% version = 0

{exports, [{field,1},{module_info,0},{module_info,1},{run,1}]}.

{attributes, []}.

{labels, 15}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2469/next-probe/projected_series.erl",
                     3}]}.
    {func_info,{atom,projected_series},{atom,run},1}.
  {label,2}.
    {test,is_list,{f,3},[{x,0}]}.
    return.
  {label,3}.
    {test,is_tuple,{f,7},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,7},
                        {list,[2,{f,6},3,{f,5},4,{f,4}]}}.
  {label,4}.
    {allocate,3,1}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{x,0},{y,2}}.
    {get_tuple_element,{x,0},3,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2469/next-probe/projected_series.erl",
                     8}]}.
    {call,1,{f,9}}. % field/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[ok]}}}}]}}.
    {get_tuple_element,{y,2},2,{x,1}}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,9}}. % field/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[ok]}}}}]}}.
    {get_tuple_element,{y,2},1,{x,1}}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,9}}. % field/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[ok]}}}}]}}.
    {get_tuple_element,{y,2},0,{x,1}}.
    {move,{x,0},{y,2}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,9}}. % field/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[ok]}}}}]}}.
    {test_heap,8,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{y,2},{x,0},{x,0}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {put_list,{y,1},{x,0},{x,0}}.
    {call_ext_last,1,{extfunc,lists,reverse,1},3}.
  {label,5}.
    {allocate,2,1}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,0},{y,1}}.
    {get_tuple_element,{x,0},0,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2469/next-probe/projected_series.erl",
                     7}]}.
    {call,1,{f,9}}. % field/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[ok]}}}}]}}.
    {get_tuple_element,{y,1},1,{x,1}}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,9}}. % field/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[ok]}}}}]}}.
    {get_tuple_element,{y,1},2,{x,1}}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,9}}. % field/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[ok]}}}}]}}.
    {test_heap,10,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{atom,right},{x,0},{x,0}}.
    {put_list,{y,1},{x,0},{x,0}}.
    {put_list,{atom,left},{x,0},{x,0}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {call_ext_last,1,{extfunc,lists,reverse,1},2}.
  {label,6}.
    {test_heap,6,1}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{atom,mark},{x,0},{x,0}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2469/next-probe/projected_series.erl",
                     6}]}.
    {call_ext_only,1,{extfunc,lists,reverse,1}}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2469/next-probe/projected_series.erl",
                     4}]}.
    {case_end,{x,0}}.


{function, field, 1, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2469/next-probe/projected_series.erl",
                     10}]}.
    {func_info,{atom,projected_series},{atom,field},1}.
  {label,9}.
    {allocate_heap,1,2,1}.
    {move,{x,0},{y,0}}.
    {bif,get,{f,0},[{atom,seen}],{x,0}}.
    {put_list,{y,0},{x,0},{x,1}}.
    {move,{atom,seen},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2469/next-probe/projected_series.erl",
                     11}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test,is_eq_exact,{f,10},[{y,0},{atom,stop}]}.
    {move,{atom,stopped},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2469/next-probe/projected_series.erl",
                     12}]}.
    {call_ext_last,1,{extfunc,erlang,error,1},1}.
  {label,10}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{atom,ok},{y,0}]}}.
    {deallocate,1}.
    return.


{function, module_info, 0, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,projected_series},{atom,module_info},0}.
  {label,12}.
    {move,{atom,projected_series},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 14}.
  {label,13}.
    {line,[]}.
    {func_info,{atom,projected_series},{atom,module_info},1}.
  {label,14}.
    {move,{x,0},{x,1}}.
    {move,{atom,projected_series},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
