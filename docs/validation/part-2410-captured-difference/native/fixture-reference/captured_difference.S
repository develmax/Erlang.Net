{module, captured_difference}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{plain,5},{run,2}]}.

{attributes, []}.

{labels, 14}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2409/next-probe/captured_difference.erl",
                     3}]}.
    {func_info,{atom,captured_difference},{atom,run},2}.
  {label,2}.
    {test,is_eq_exact,{f,3},[{x,0},{atom,a}]}.
    {line,[{location,"artifacts/beam-local/part-2409/next-probe/captured_difference.erl",
                     4}]}.
    {bif,map_get,{f,0},[{atom,z},{x,1}],{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2409/next-probe/captured_difference.erl",
                     5}]}.
    {bif,map_get,{f,0},[{atom,rows},{tr,{x,1},{t_map,any,any}}],{x,2}}.
    {line,[{location,"artifacts/beam-local/part-2409/next-probe/captured_difference.erl",
                     6}]}.
    {bif,map_get,{f,0},[{atom,skip},{tr,{x,1},{t_map,any,any}}],{x,1}}.
    {allocate_heap,0,{alloc,[{words,2},{floats,0},{funs,1}]},3}.
    {make_fun3,{f,13},0,0,{x,0},{list,[{x,1},{x,0}]}}.
    {'%',{var_info,{x,0},[{fun_type,{t_cons,any,any}}]}}.
    {move,nil,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2409/next-probe/captured_difference.erl",
                     7}]}.
    {call_ext,3,{extfunc,maps,fold,3}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,done},{x,0}]}}.
    {deallocate,0}.
    return.
  {label,3}.
    {move,{atom,other},{x,0}}.
    return.


{function, plain, 5, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2409/next-probe/captured_difference.erl",
                     9}]}.
    {func_info,{atom,captured_difference},{atom,plain},5}.
  {label,5}.
    {allocate,3,5}.
    {move,{x,4},{y,0}}.
    {move,{x,2},{y,1}}.
    {move,{x,0},{y,2}}.
    {move,{x,1},{x,0}}.
    {move,{x,3},{x,1}}.
    {call_ext,2,{extfunc,erlang,'--',2}}.
    {move,{y,0},{x,2}}.
    {move,{x,0},{x,1}}.
    {move,{y,1},{x,3}}.
    {move,{y,2},{x,0}}.
    {call_last,4,{f,7},3}. % add/4


{function, add, 4, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2409/next-probe/captured_difference.erl",
                     10}]}.
    {func_info,{atom,captured_difference},{atom,add},4}.
  {label,7}.
    {'%',{var_info,{x,1},[{type,{t_list,any,nil}}]}}.
    {test_heap,6,4}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    {put_list,{x,0},{x,3},{x,0}}.
    return.


{function, module_info, 0, 9}.
  {label,8}.
    {line,[]}.
    {func_info,{atom,captured_difference},{atom,module_info},0}.
  {label,9}.
    {move,{atom,captured_difference},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 11}.
  {label,10}.
    {line,[]}.
    {func_info,{atom,captured_difference},{atom,module_info},1}.
  {label,11}.
    {move,{x,0},{x,1}}.
    {move,{atom,captured_difference},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-run/2-fun-0-', 5, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2409/next-probe/captured_difference.erl",
                     7}]}.
    {func_info,{atom,captured_difference},{atom,'-run/2-fun-0-'},5}.
  {label,13}.
    {allocate,3,5}.
    {move,{x,4},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{x,0}}.
    {move,{x,3},{x,1}}.
    {call_ext,2,{extfunc,erlang,'--',2}}.
    {move,{y,0},{x,2}}.
    {move,{x,0},{x,1}}.
    {move,{y,2},{x,3}}.
    {move,{y,1},{x,0}}.
    {call_last,4,{f,7},3}. % add/4
