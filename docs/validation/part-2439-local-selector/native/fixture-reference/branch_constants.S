{module, branch_constants}.  %% version = 0

{exports, [{escape,0},
           {lookup,1},
           {mixed,3},
           {module_info,0},
           {module_info,1},
           {open,3},
           {relay,3},
           {run,2}]}.

{attributes, []}.

{labels, 29}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2439/next-probe/branch_constants.erl",
                     3}]}.
    {func_info,{atom,branch_constants},{atom,run},2}.
  {label,2}.
    {move,{atom,forever},{x,2}}.
    {call_only,3,{f,4}}. % select/3


{function, select, 3, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2439/next-probe/branch_constants.erl",
                     4}]}.
    {func_info,{atom,branch_constants},{atom,select},3}.
  {label,4}.
    {'%',{var_info,{x,2},[{type,{t_atom,[forever]}}]}}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2439/next-probe/branch_constants.erl",
                     5}]}.
    {call,1,{f,19}}. % resolve/1
    {test,is_tagged_tuple,{f,5},[{x,0},2,{atom,ok}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {move,{atom,forever},{x,2}}.
    {move,{y,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2439/next-probe/branch_constants.erl",
                     6}]}.
    {call_ext_last,3,{extfunc,branch_constants,relay,3},1}.
  {label,5}.
    {deallocate,1}.
    return.


{function, mixed, 3, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2439/next-probe/branch_constants.erl",
                     9}]}.
    {func_info,{atom,branch_constants},{atom,mixed},3}.
  {label,7}.
    {select_val,{x,2},{f,6},{list,[{atom,false},{f,9},{atom,true},{f,8}]}}.
  {label,8}.
    {move,{atom,forever},{x,2}}.
    {call_only,3,{f,11}}. % alternate/3
  {label,9}.
    {move,{atom,now},{x,2}}.
    {call_only,3,{f,11}}. % alternate/3


{function, alternate, 3, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2439/next-probe/branch_constants.erl",
                     11}]}.
    {func_info,{atom,branch_constants},{atom,alternate},3}.
  {label,11}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2439/next-probe/branch_constants.erl",
                     12}]}.
    {call,1,{f,19}}. % resolve/1
    {test,is_tagged_tuple,{f,12},[{x,0},2,{atom,ok}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2439/next-probe/branch_constants.erl",
                     13}]}.
    {call_ext_last,3,{extfunc,branch_constants,relay,3},2}.
  {label,12}.
    {deallocate,2}.
    return.


{function, open, 3, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2439/next-probe/branch_constants.erl",
                     16}]}.
    {func_info,{atom,branch_constants},{atom,open},3}.
  {label,14}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2439/next-probe/branch_constants.erl",
                     17}]}.
    {call,1,{f,19}}. % resolve/1
    {test,is_tagged_tuple,{f,15},[{x,0},2,{atom,ok}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2439/next-probe/branch_constants.erl",
                     18}]}.
    {call_ext_last,3,{extfunc,branch_constants,relay,3},2}.
  {label,15}.
    {deallocate,2}.
    return.


{function, escape, 0, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2439/next-probe/branch_constants.erl",
                     21}]}.
    {func_info,{atom,branch_constants},{atom,escape},0}.
  {label,17}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},0}.
    {make_fun3,{f,11},0,0,{x,0},{list,[]}}.
    return.


{function, resolve, 1, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2439/next-probe/branch_constants.erl",
                     22}]}.
    {func_info,{atom,branch_constants},{atom,resolve},1}.
  {label,19}.
    {call_ext_only,1,{extfunc,branch_constants,lookup,1}}.


{function, lookup, 1, 21}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2439/next-probe/branch_constants.erl",
                     23}]}.
    {func_info,{atom,branch_constants},{atom,lookup},1}.
  {label,21}.
    {test,is_eq_exact,{f,22},[{x,0},{atom,fail}]}.
    {move,{atom,missing},{x,0}}.
    return.
  {label,22}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.


{function, relay, 3, 24}.
  {label,23}.
    {line,[{location,"artifacts/beam-local/part-2439/next-probe/branch_constants.erl",
                     25}]}.
    {func_info,{atom,branch_constants},{atom,relay},3}.
  {label,24}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    return.


{function, module_info, 0, 26}.
  {label,25}.
    {line,[]}.
    {func_info,{atom,branch_constants},{atom,module_info},0}.
  {label,26}.
    {move,{atom,branch_constants},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 28}.
  {label,27}.
    {line,[]}.
    {func_info,{atom,branch_constants},{atom,module_info},1}.
  {label,28}.
    {move,{x,0},{x,1}}.
    {move,{atom,branch_constants},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
