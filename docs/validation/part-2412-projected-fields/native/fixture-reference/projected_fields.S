{module, projected_fields}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{open,1},{run,1},{run,3}]}.

{attributes, []}.

{labels, 22}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2411/next-probe/projected_fields.erl",
                     3}]}.
    {func_info,{atom,projected_fields},{atom,run},1}.
  {label,2}.
    {allocate,0,1}.
    {call,1,{f,6}}. % wrap/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {call_last,1,{f,8},0}. % parts/1


{function, run, 3, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2411/next-probe/projected_fields.erl",
                     4}]}.
    {func_info,{atom,projected_fields},{atom,run},3}.
  {label,4}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {call,1,{f,6}}. % wrap/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {call_last,3,{f,10},2}. % parts/3


{function, wrap, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2411/next-probe/projected_fields.erl",
                     5}]}.
    {func_info,{atom,projected_fields},{atom,wrap},1}.
  {label,6}.
    {test,is_tuple,{f,5},[{x,0}]}.
    {test,test_arity,{f,5},[{x,0},2]}.
    return.


{function, parts, 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2411/next-probe/projected_fields.erl",
                     6}]}.
    {func_info,{atom,projected_fields},{atom,parts},1}.
  {label,8}.
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {test,is_tuple,{f,7},[{x,1}]}.
    {test,test_arity,{f,7},[{x,1},2]}.
    {get_tuple_element,{x,1},0,{x,3}}.
    {test,is_tuple,{f,7},[{x,3}]}.
    {test,test_arity,{f,7},[{x,3},3]}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {test,is_tuple,{f,7},[{x,1}]}.
    {test,test_arity,{f,7},[{x,1},3]}.
    {allocate,6,4}.
    {init_yregs,{list,[{y,0},{y,1},{y,2}]}}.
    {move,{x,3},{y,3}}.
    {move,{x,1},{y,4}}.
    {move,{x,2},{y,5}}.
    {get_tuple_element,{x,3},2,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2411/next-probe/projected_fields.erl",
                     7}]}.
    {call,1,{f,16}}. % map/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[v]}}}}]}}.
    {get_tuple_element,{y,3},1,{x,1}}.
    {move,{x,0},{y,2}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,16}}. % map/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[v]}}}}]}}.
    {get_tuple_element,{y,4},0,{x,1}}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,16}}. % map/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[v]}}}}]}}.
    {get_tuple_element,{y,4},1,{x,1}}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,16}}. % map/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[v]}}}}]}}.
    {get_tuple_element,{y,4},2,{x,1}}.
    {move,{x,0},{y,4}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,16}}. % map/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[v]}}}}]}}.
    {swap,{y,5},{x,0}}.
    {call,1,{f,16}}. % map/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[v]}}}}]}}.
    {test_heap,14,1}.
    {get_tuple_element,{y,3},0,{x,1}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{y,5},{x,0},{x,0}}.
    {put_list,{y,4},{x,0},{x,0}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {put_list,{y,1},{x,0},{x,0}}.
    {put_list,{y,2},{x,0},{x,1}}.
    {move,{atom,row},{x,0}}.
    {call_last,2,{f,14},6}. % deliver/2


{function, parts, 3, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2411/next-probe/projected_fields.erl",
                     8}]}.
    {func_info,{atom,projected_fields},{atom,parts},3}.
  {label,10}.
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {get_tuple_element,{x,0},0,{x,3}}.
    {get_tuple_element,{x,0},1,{x,4}}.
    {test,is_tuple,{f,9},[{x,3}]}.
    {test,test_arity,{f,9},[{x,3},2]}.
    {get_tuple_element,{x,3},0,{x,5}}.
    {test,is_tuple,{f,9},[{x,5}]}.
    {test,test_arity,{f,9},[{x,5},3]}.
    {get_tuple_element,{x,3},1,{x,3}}.
    {test,is_tuple,{f,9},[{x,3}]}.
    {test,test_arity,{f,9},[{x,3},3]}.
    {allocate,7,6}.
    {init_yregs,{list,[{y,0},{y,1},{y,2}]}}.
    {move,{x,5},{y,3}}.
    {move,{x,3},{y,4}}.
    {move,{x,4},{y,5}}.
    {move,{x,2},{y,6}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2411/next-probe/projected_fields.erl",
                     9}]}.
    {call_ext,1,{extfunc,erlang,atom_to_list,1}}.
    {move,{y,6},{x,1}}.
    {init_yregs,{list,[{y,6}]}}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {get_tuple_element,{y,3},2,{x,1}}.
    {move,{x,0},{y,6}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2411/next-probe/projected_fields.erl",
                     10}]}.
    {call,1,{f,16}}. % map/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[v]}}}}]}}.
    {get_tuple_element,{y,3},1,{x,1}}.
    {move,{x,0},{y,2}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,16}}. % map/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[v]}}}}]}}.
    {get_tuple_element,{y,4},0,{x,1}}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,16}}. % map/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[v]}}}}]}}.
    {get_tuple_element,{y,4},1,{x,1}}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,16}}. % map/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[v]}}}}]}}.
    {get_tuple_element,{y,4},2,{x,1}}.
    {move,{x,0},{y,4}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,16}}. % map/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[v]}}}}]}}.
    {swap,{y,5},{x,0}}.
    {call,1,{f,16}}. % map/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[v]}}}}]}}.
    {test_heap,16,1}.
    {get_tuple_element,{y,3},0,{x,1}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{y,5},{x,0},{x,0}}.
    {put_list,{y,4},{x,0},{x,0}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {put_list,{y,1},{x,0},{x,0}}.
    {put_list,{y,2},{x,0},{x,0}}.
    {put_list,{y,6},{x,0},{x,1}}.
    {move,{atom,row},{x,0}}.
    {call_last,2,{f,14},7}. % deliver/2


{function, open, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2411/next-probe/projected_fields.erl",
                     11}]}.
    {func_info,{atom,projected_fields},{atom,open},1}.
  {label,12}.
    {test,is_tuple,{f,11},[{x,0}]}.
    {test,test_arity,{f,11},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {test,is_tuple,{f,11},[{x,1}]}.
    {test,test_arity,{f,11},[{x,1},2]}.
    {get_tuple_element,{x,1},0,{x,3}}.
    {test,is_tuple,{f,11},[{x,3}]}.
    {test,test_arity,{f,11},[{x,3},3]}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {test,is_tuple,{f,11},[{x,1}]}.
    {test,test_arity,{f,11},[{x,1},3]}.
    {allocate,6,4}.
    {init_yregs,{list,[{y,0},{y,1},{y,2}]}}.
    {move,{x,3},{y,3}}.
    {move,{x,1},{y,4}}.
    {move,{x,2},{y,5}}.
    {get_tuple_element,{x,3},2,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2411/next-probe/projected_fields.erl",
                     12}]}.
    {call,1,{f,16}}. % map/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[v]}}}}]}}.
    {get_tuple_element,{y,3},1,{x,1}}.
    {move,{x,0},{y,2}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,16}}. % map/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[v]}}}}]}}.
    {get_tuple_element,{y,4},0,{x,1}}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,16}}. % map/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[v]}}}}]}}.
    {get_tuple_element,{y,4},1,{x,1}}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,16}}. % map/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[v]}}}}]}}.
    {get_tuple_element,{y,4},2,{x,1}}.
    {move,{x,0},{y,4}}.
    {move,{x,1},{x,0}}.
    {call,1,{f,16}}. % map/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[v]}}}}]}}.
    {swap,{y,5},{x,0}}.
    {call,1,{f,16}}. % map/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[v]}}}}]}}.
    {test_heap,14,1}.
    {get_tuple_element,{y,3},0,{x,1}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{y,5},{x,0},{x,0}}.
    {put_list,{y,4},{x,0},{x,0}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {put_list,{y,1},{x,0},{x,0}}.
    {put_list,{y,2},{x,0},{x,1}}.
    {move,{atom,row},{x,0}}.
    {call_last,2,{f,14},6}. % deliver/2


{function, deliver, 2, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2411/next-probe/projected_fields.erl",
                     13}]}.
    {func_info,{atom,projected_fields},{atom,deliver},2}.
  {label,14}.
    {'%',{var_info,{x,0},[{type,{t_atom,[row]}}]}}.
    {'%',{var_info,{x,1},[{type,{t_cons,any,nil}}]}}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{atom,row},{x,1}]}}.
    return.


{function, map, 1, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2411/next-probe/projected_fields.erl",
                     14}]}.
    {func_info,{atom,projected_fields},{atom,map},1}.
  {label,16}.
    {test,is_eq_exact,{f,17},[{x,0},{atom,fail}]}.
    {move,{atom,selected},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
  {label,17}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,v},{x,0}]}}.
    return.


{function, module_info, 0, 19}.
  {label,18}.
    {line,[]}.
    {func_info,{atom,projected_fields},{atom,module_info},0}.
  {label,19}.
    {move,{atom,projected_fields},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 21}.
  {label,20}.
    {line,[]}.
    {func_info,{atom,projected_fields},{atom,module_info},1}.
  {label,21}.
    {move,{x,0},{x,1}}.
    {move,{atom,projected_fields},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
