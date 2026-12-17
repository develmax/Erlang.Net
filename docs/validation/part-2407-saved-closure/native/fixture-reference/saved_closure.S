{module, saved_closure}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,3}]}.

{attributes, []}.

{labels, 15}.


{function, run, 3, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2406/next-probe/saved_closure.erl",
                     3}]}.
    {func_info,{atom,saved_closure},{atom,run},3}.
  {label,2}.
    {allocate_heap,1,{alloc,[{words,3},{floats,0},{funs,1}]},3}.
    {make_fun3,{f,14},0,0,{y,0},{list,[{x,0},{x,1},{x,2}]}}.
    {'%',{var_info,{y,0},[{fun_type,{t_cons,any,any}}]}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2406/next-probe/saved_closure.erl",
                     4}]}.
    {call,1,{f,6}}. % items/1
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {move,nil,{x,1}}.
    {move,{x,0},{x,2}}.
    {move,{y,0},{x,0}}.
    {trim,1,0}.
    {call_ext,3,{extfunc,lists,foldl,3}}.
    {call_last,1,{f,8},0}. % result/1


{function, combine, 4, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2406/next-probe/saved_closure.erl",
                     5}]}.
    {func_info,{atom,saved_closure},{atom,combine},4}.
  {label,4}.
    {test_heap,5,4}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2},{x,3}]}}.
    return.


{function, items, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2406/next-probe/saved_closure.erl",
                     6}]}.
    {func_info,{atom,saved_closure},{atom,items},1}.
  {label,6}.
    {call_ext_only,1,{extfunc,lists,reverse,1}}.


{function, result, 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2406/next-probe/saved_closure.erl",
                     7}]}.
    {func_info,{atom,saved_closure},{atom,result},1}.
  {label,8}.
    {'%',{var_info,{x,0},[{type,{t_list,any,any}}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.


{function, module_info, 0, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,saved_closure},{atom,module_info},0}.
  {label,10}.
    {move,{atom,saved_closure},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,saved_closure},{atom,module_info},1}.
  {label,12}.
    {move,{x,0},{x,1}}.
    {move,{atom,saved_closure},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-run/3-fun-0-', 5, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2406/next-probe/saved_closure.erl",
                     4}]}.
    {func_info,{atom,saved_closure},{atom,'-run/3-fun-0-'},5}.
  {label,14}.
    {allocate,1,5}.
    {move,{x,1},{y,0}}.
    {move,{x,3},{x,1}}.
    {move,{x,0},{x,3}}.
    {move,{x,2},{x,0}}.
    {move,{x,4},{x,2}}.
    {call,4,{f,4}}. % combine/4
    {'%',{var_info,{x,0},[{type,{t_tuple,4,true,#{}}}]}}.
    {test_heap,2,1}.
    {put_list,{x,0},{y,0},{x,0}}.
    {deallocate,1}.
    return.
