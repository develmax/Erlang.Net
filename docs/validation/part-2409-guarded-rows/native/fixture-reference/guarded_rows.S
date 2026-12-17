{module, guarded_rows}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,1}]}.

{attributes, []}.

{labels, 15}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2408/next-probe/guarded_rows.erl",
                     3}]}.
    {func_info,{atom,guarded_rows},{atom,run},1}.
  {label,2}.
    {test,is_nonempty_list,{f,4},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,2}}.
    {test,is_nonempty_list,{f,5},[{x,2}]}.
    {get_hd,{x,2},{x,3}}.
    {test,is_tuple,{f,5},[{x,3}]}.
    {test,is_eq,{f,3},[{x,1},{integer,7}]}.
    {test_heap,6,3}.
    {put_tuple2,{x,0},{list,[{atom,data},{x,2}]}}.
    {put_tuple2,{x,0},{list,[{x,0},{atom,fallback}]}}.
    return.
  {label,3}.
    {test_heap,6,2}.
    {put_tuple2,{x,0},{list,[{x,1},{integer,7}]}}.
    {put_tuple2,{x,0},{list,[{atom,wrong},{x,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2408/next-probe/guarded_rows.erl",
                     4}]}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
  {label,4}.
    {test,is_tagged_tuple,{f,5},[{x,0},2,{atom,key}]}.
    {test_heap,3,1}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.
  {label,5}.
    {allocate_heap,1,2,1}.
    {move,{x,0},{y,0}}.
    {put_list,{x,0},nil,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2408/next-probe/guarded_rows.erl",
                     8}]}.
    {call,1,{f,8}}. % scan/1
    {'%',{var_info,{x,0},[{type,{t_atom,[false,true]}}]}}.
    {test,is_eq_exact,{f,6},[{x,0},{atom,true}]}.
    {test_heap,6,0}.
    {put_tuple2,{x,0},{list,[{atom,key},{y,0}]}}.
    {put_tuple2,{x,0},{list,[{x,0},{y,0}]}}.
    {deallocate,1}.
    return.
  {label,6}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{y,0},{atom,fallback}]}}.
    {deallocate,1}.
    return.


{function, scan, 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2408/next-probe/guarded_rows.erl",
                     12}]}.
    {func_info,{atom,guarded_rows},{atom,scan},1}.
  {label,8}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,10},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_eq_exact,{f,9},[{x,1},{atom,skip}]}.
    {move,{atom,false},{x,0}}.
    return.
  {label,9}.
    {call_only,1,{f,8}}. % scan/1
  {label,10}.
    {move,{atom,true},{x,0}}.
    return.


{function, module_info, 0, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,guarded_rows},{atom,module_info},0}.
  {label,12}.
    {move,{atom,guarded_rows},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 14}.
  {label,13}.
    {line,[]}.
    {func_info,{atom,guarded_rows},{atom,module_info},1}.
  {label,14}.
    {move,{x,0},{x,1}}.
    {move,{atom,guarded_rows},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
