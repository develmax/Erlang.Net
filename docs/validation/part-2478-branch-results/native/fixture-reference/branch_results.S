{module, branch_results}.  %% version = 0

{exports, [{keep,1},{module_info,0},{module_info,1},{run,1}]}.

{attributes, []}.

{labels, 16}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2478/next-probe/branch_results.erl",
                     3}]}.
    {func_info,{atom,branch_results},{atom,run},1}.
  {label,2}.
    {test,is_eq_exact,{f,3},[{x,0},{integer,0}]}.
    {allocate,1,0}.
    {init_yregs,{list,[{y,0}]}}.
    {call,0,{f,8}}. % seed/0
    {'%',{var_info,{x,0},[{type,{t_cons,{t_atom,[first]},nil}}]}}.
    {move,{x,0},{y,0}}.
    {move,{integer,0},{x,0}}.
    {call,1,{f,10}}. % item/1
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_ext_last,2,{extfunc,lists,append,2},1}.
  {label,3}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2478/next-probe/branch_results.erl",
                     4}]}.
    {call,0,{f,8}}. % seed/0
    {'%',{var_info,{x,0},[{type,{t_cons,{t_atom,[first]},nil}}]}}.
    {swap,{y,0},{x,0}}.
    {call,1,{f,10}}. % item/1
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_ext_last,2,{extfunc,lists,append,2},1}.


{function, keep, 1, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2478/next-probe/branch_results.erl",
                     5}]}.
    {func_info,{atom,branch_results},{atom,keep},1}.
  {label,5}.
    {test,is_eq_exact,{f,6},[{x,0},{integer,0}]}.
    {allocate,1,0}.
    {init_yregs,{list,[{y,0}]}}.
    {call,0,{f,8}}. % seed/0
    {'%',{var_info,{x,0},[{type,{t_cons,{t_atom,[first]},nil}}]}}.
    {move,{x,0},{y,0}}.
    {move,{integer,0},{x,0}}.
    {call,1,{f,10}}. % item/1
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {trim,1,0}.
    {call_ext,2,{extfunc,lists,append,2}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{x,0},{integer,0}]}}.
    {deallocate,0}.
    return.
  {label,6}.
    {allocate,2,1}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,0},{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2478/next-probe/branch_results.erl",
                     6}]}.
    {call,0,{f,8}}. % seed/0
    {'%',{var_info,{x,0},[{type,{t_cons,{t_atom,[first]},nil}}]}}.
    {move,{x,0},{y,0}}.
    {move,{y,1},{x,0}}.
    {call,1,{f,10}}. % item/1
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {trim,1,1}.
    {call_ext,2,{extfunc,lists,append,2}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{x,0},{y,0}]}}.
    {deallocate,1}.
    return.


{function, seed, 0, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2478/next-probe/branch_results.erl",
                     7}]}.
    {func_info,{atom,branch_results},{atom,seed},0}.
  {label,8}.
    {allocate,0,0}.
    {move,{atom,seed},{x,1}}.
    {move,{atom,order},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{literal,[first]},{x,0}}.
    {deallocate,0}.
    return.


{function, item, 1, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2478/next-probe/branch_results.erl",
                     8}]}.
    {func_info,{atom,branch_results},{atom,item},1}.
  {label,10}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {move,{atom,order},{x,0}}.
    {call_ext,1,{extfunc,erlang,erase,1}}.
    {test,is_eq_exact,{f,11},[{x,0},{atom,seed}]}.
    {test_heap,2,0}.
    {put_list,{y,0},nil,{x,0}}.
    {deallocate,1}.
    return.
  {label,11}.
    {badmatch,{x,0}}.


{function, module_info, 0, 13}.
  {label,12}.
    {line,[]}.
    {func_info,{atom,branch_results},{atom,module_info},0}.
  {label,13}.
    {move,{atom,branch_results},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 15}.
  {label,14}.
    {line,[]}.
    {func_info,{atom,branch_results},{atom,module_info},1}.
  {label,15}.
    {move,{x,0},{x,1}}.
    {move,{atom,branch_results},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
