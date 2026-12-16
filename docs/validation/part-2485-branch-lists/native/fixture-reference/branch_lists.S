{module, branch_lists}.  %% version = 0

{exports, [{measured,2},{module_info,0},{module_info,1},{run,1},{unchecked,2}]}.

{attributes, []}.

{labels, 28}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2485/next-probe/branch_lists.erl",
                     4}]}.
    {func_info,{atom,branch_lists},{atom,run},1}.
  {label,2}.
    {allocate,1,1}.
    {'try',{y,0},{f,3}}.
    {line,[{location,"artifacts/beam-local/part-2485/next-probe/branch_lists.erl",
                     5}]}.
    {call,1,{f,12}}. % id/1
    {try_end,{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{literal,[a,b,c]},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2485/next-probe/branch_lists.erl",
                     8}]}.
    {call,2,{f,26}}. % '-run/1-lc$^0/1-0-'/2
    {'%',{var_info,{x,0},[{type,nil}]}}.
    {move,{atom,done},{x,0}}.
    {deallocate,1}.
    return.
  {label,3}.
    {try_case,{y,0}}.
    {test,is_eq_exact,
          {f,4},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
    {deallocate,1}.
    return.
  {label,4}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.


{function, unchecked, 2, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2485/next-probe/branch_lists.erl",
                     11}]}.
    {func_info,{atom,branch_lists},{atom,unchecked},2}.
  {label,6}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {'try',{y,1},{f,7}}.
    {line,[{location,"artifacts/beam-local/part-2485/next-probe/branch_lists.erl",
                     12}]}.
    {call,1,{f,12}}. % id/1
    {try_end,{y,1}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {trim,2,0}.
    {line,[{location,"artifacts/beam-local/part-2485/next-probe/branch_lists.erl",
                     14}]}.
    {call,2,{f,22}}. % '-unchecked/2-lc$^0/1-0-'/2
    {'%',{var_info,{x,0},[{type,nil}]}}.
    {move,{atom,done},{x,0}}.
    {deallocate,0}.
    return.
  {label,7}.
    {try_case,{y,1}}.
    {test,is_eq_exact,
          {f,8},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
    {deallocate,2}.
    return.
  {label,8}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.


{function, measured, 2, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2485/next-probe/branch_lists.erl",
                     17}]}.
    {func_info,{atom,branch_lists},{atom,measured},2}.
  {label,10}.
    {test,is_tagged_tuple,{f,9},[{x,1},2,{atom,state}]}.
    {line,[{location,"artifacts/beam-local/part-2485/next-probe/branch_lists.erl",
                     18}]}.
    {gc_bif,length,{f,0},2,[{x,0}],{x,2}}.
    {allocate,2,3}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,2},{x,1}}.
    {move,{atom,size},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,1},{x,0}}.
    {move,{y,0},{y,1}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2485/next-probe/branch_lists.erl",
                     19}]}.
    {call,1,{f,18}}. % '-measured/2-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test_heap,3,1}.
    {update_record,{atom,reuse},
                   2,
                   {tr,{y,0},{t_tuple,2,true,#{1 => {t_atom,[state]}}}},
                   {x,0},
                   {list,[2,{tr,{x,0},{t_list,any,nil}}]}}.
    {deallocate,1}.
    return.


{function, id, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2485/next-probe/branch_lists.erl",
                     20}]}.
    {func_info,{atom,branch_lists},{atom,id},1}.
  {label,12}.
    return.


{function, module_info, 0, 14}.
  {label,13}.
    {line,[]}.
    {func_info,{atom,branch_lists},{atom,module_info},0}.
  {label,14}.
    {move,{atom,branch_lists},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 16}.
  {label,15}.
    {line,[]}.
    {func_info,{atom,branch_lists},{atom,module_info},1}.
  {label,16}.
    {move,{x,0},{x,1}}.
    {move,{atom,branch_lists},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-measured/2-lc$^0/1-0-', 1, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2485/next-probe/branch_lists.erl",
                     19}]}.
    {func_info,{atom,branch_lists},{atom,'-measured/2-lc$^0/1-0-'},1}.
  {label,18}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,20},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tuple,{f,19},[{x,1}]}.
    {test,test_arity,{f,19},[{x,1},2]}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {get_tuple_element,{x,1},0,{x,0}}.
    {call,1,{f,12}}. % id/1
    {swap,{y,0},{x,0}}.
    {call,1,{f,18}}. % '-measured/2-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,19}.
    {call_only,1,{f,18}}. % '-measured/2-lc$^0/1-0-'/1
  {label,20}.
    return.


{function, '-unchecked/2-lc$^0/1-0-', 2, 22}.
  {label,21}.
    {line,[{location,"artifacts/beam-local/part-2485/next-probe/branch_lists.erl",
                     14}]}.
    {func_info,{atom,branch_lists},{atom,'-unchecked/2-lc$^0/1-0-'},2}.
  {label,22}.
    {test,is_nonempty_list,{f,23},[{x,0}]}.
    {allocate,2,2}.
    {move,{x,1},{y,1}}.
    {get_list,{x,0},{x,1},{y,0}}.
    {move,{y,1},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,1},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,22},2}. % '-unchecked/2-lc$^0/1-0-'/2
  {label,23}.
    {test,is_nil,{f,24},[{x,0}]}.
    return.
  {label,24}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-run/1-lc$^0/1-0-', 2, 26}.
  {label,25}.
    {line,[{location,"artifacts/beam-local/part-2485/next-probe/branch_lists.erl",
                     8}]}.
    {func_info,{atom,branch_lists},{atom,'-run/1-lc$^0/1-0-'},2}.
  {label,26}.
    {'%',{var_info,{x,0},[{type,{t_list,{t_atom,[a,b,c]},nil}}]}}.
    {test,is_nonempty_list,{f,27},[{x,0}]}.
    {allocate,2,2}.
    {move,{x,1},{y,1}}.
    {get_list,{x,0},{x,1},{y,0}}.
    {move,{y,1},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,1},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,26},2}. % '-run/1-lc$^0/1-0-'/2
  {label,27}.
    return.
