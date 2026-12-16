{module, saved_products}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{other,2},{run,3}]}.

{attributes, []}.

{labels, 15}.


{function, run, 3, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2458/next-probe/saved_products.erl",
                     3}]}.
    {func_info,{atom,saved_products},{atom,run},3}.
  {label,2}.
    {allocate,1,3}.
    {move,{x,0},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2458/next-probe/saved_products.erl",
                     4}]}.
    {call,3,{f,5}}. % prepare/3
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {swap,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2458/next-probe/saved_products.erl",
                     5}]}.
    {call,1,{f,7}}. % key/1
    {test,is_eq_exact,{f,3},[{x,0},{atom,none}]}.
    {test_heap,5,0}.
    {put_list,{y,0},nil,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,node},{x,0}]}}.
    {deallocate,1}.
    return.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2458/next-probe/saved_products.erl",
                     7}]}.
    {call_ext,1,{extfunc,erlang,atom_to_list,1}}.
    {test_heap,11,1}.
    {put_tuple2,{x,0},{list,[{atom,id},{x,0}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{y,0},nil,{x,1}}.
    {put_tuple2,{x,0},{list,[{atom,node},{x,0},{x,1}]}}.
    {deallocate,1}.
    return.


{function, prepare, 3, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2458/next-probe/saved_products.erl",
                     9}]}.
    {func_info,{atom,saved_products},{atom,prepare},3}.
  {label,5}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{x,1}}.
    {move,{atom,saved},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{y,1},{y,0}]}}.
    {deallocate,2}.
    return.


{function, key, 1, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2458/next-probe/saved_products.erl",
                     10}]}.
    {func_info,{atom,saved_products},{atom,key},1}.
  {label,7}.
    return.


{function, other, 2, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2458/next-probe/saved_products.erl",
                     11}]}.
    {func_info,{atom,saved_products},{atom,other},2}.
  {label,9}.
    {allocate,2,2}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{x,2}}.
    {line,[{location,"artifacts/beam-local/part-2458/next-probe/saved_products.erl",
                     12}]}.
    {call,3,{f,5}}. % prepare/3
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {move,{x,0},{y,0}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2458/next-probe/saved_products.erl",
                     13}]}.
    {call,1,{f,7}}. % key/1
    {test,is_eq_exact,{f,10},[{x,0},{atom,none}]}.
    {test_heap,5,0}.
    {put_list,{y,0},nil,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,node},{x,0}]}}.
    {deallocate,2}.
    return.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2458/next-probe/saved_products.erl",
                     15}]}.
    {call_ext,1,{extfunc,erlang,atom_to_list,1}}.
    {test_heap,13,1}.
    {put_tuple2,{x,0},{list,[{atom,id},{x,0}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{y,1},nil,{x,1}}.
    {put_list,{y,0},{x,1},{x,1}}.
    {put_tuple2,{x,0},{list,[{atom,pair},{x,0},{x,1}]}}.
    {deallocate,2}.
    return.


{function, module_info, 0, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,saved_products},{atom,module_info},0}.
  {label,12}.
    {move,{atom,saved_products},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 14}.
  {label,13}.
    {line,[]}.
    {func_info,{atom,saved_products},{atom,module_info},1}.
  {label,14}.
    {move,{x,0},{x,1}}.
    {move,{atom,saved_products},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
