{module, pair_flow}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,2},{unknown,2}]}.

{attributes, []}.

{labels, 27}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2407/next-probe/pair_flow.erl",
                     3}]}.
    {func_info,{atom,pair_flow},{atom,run},2}.
  {label,2}.
    {allocate,3,2}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{x,1},{y,2}}.
    {line,[{location,"artifacts/beam-local/part-2407/next-probe/pair_flow.erl",
                     4}]}.
    {call,1,{f,15}}. % split/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{y,1}}.
    {move,{x,1},{x,0}}.
    {move,{y,2},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2407/next-probe/pair_flow.erl",
                     5}]}.
    {call,2,{f,18}}. % check/2
    {test,is_tuple,{f,5},[{x,0}]}.
    {test,test_arity,{f,5},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{y,0}}.
    {select_val,{x,1},{f,5},{list,[{atom,error},{f,4},{atom,ok},{f,3}]}}.
  {label,3}.
    {move,{y,2},{x,0}}.
    {move,{y,0},{y,2}}.
    {trim,1,2}.
    {line,[{location,"artifacts/beam-local/part-2407/next-probe/pair_flow.erl",
                     6}]}.
    {call,1,{f,20}}. % adapt/1
    {'%',{var_info,{x,0},[{type,{t_integer,{0,288230376151711743}}}]}}.
    {move,{x,0},{x,1}}.
    {move,{y,1},{x,2}}.
    {move,{y,0},{x,0}}.
    {call_last,3,{f,22},2}. % finish/3
  {label,4}.
    {deallocate,3}.
    return.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2407/next-probe/pair_flow.erl",
                     5}]}.
    {case_end,{x,0}}.


{function, unknown, 2, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2407/next-probe/pair_flow.erl",
                     9}]}.
    {func_info,{atom,pair_flow},{atom,unknown},2}.
  {label,7}.
    {allocate,3,2}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{x,1},{y,2}}.
    {line,[{location,"artifacts/beam-local/part-2407/next-probe/pair_flow.erl",
                     10}]}.
    {call,1,{f,13}}. % unsafe/1
    {test,is_tuple,{f,11},[{x,0}]}.
    {test,test_arity,{f,11},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{y,1}}.
    {move,{x,1},{x,0}}.
    {move,{y,2},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2407/next-probe/pair_flow.erl",
                     11}]}.
    {call,2,{f,18}}. % check/2
    {test,is_tuple,{f,10},[{x,0}]}.
    {test,test_arity,{f,10},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{y,0}}.
    {select_val,{x,1},{f,10},{list,[{atom,error},{f,9},{atom,ok},{f,8}]}}.
  {label,8}.
    {move,{y,2},{x,0}}.
    {move,{y,0},{y,2}}.
    {trim,1,2}.
    {line,[{location,"artifacts/beam-local/part-2407/next-probe/pair_flow.erl",
                     12}]}.
    {call,1,{f,20}}. % adapt/1
    {'%',{var_info,{x,0},[{type,{t_integer,{0,288230376151711743}}}]}}.
    {move,{x,0},{x,1}}.
    {move,{y,1},{x,2}}.
    {move,{y,0},{x,0}}.
    {call_last,3,{f,22},2}. % finish/3
  {label,9}.
    {deallocate,3}.
    return.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2407/next-probe/pair_flow.erl",
                     11}]}.
    {case_end,{x,0}}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2407/next-probe/pair_flow.erl",
                     10}]}.
    {badmatch,{x,0}}.


{function, unsafe, 1, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2407/next-probe/pair_flow.erl",
                     15}]}.
    {func_info,{atom,pair_flow},{atom,unsafe},1}.
  {label,13}.
    return.


{function, split, 1, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2407/next-probe/pair_flow.erl",
                     16}]}.
    {func_info,{atom,pair_flow},{atom,split},1}.
  {label,15}.
    {test,is_tagged_tuple,{f,16},[{x,0},3,{atom,item}]}.
    {test_heap,3,1}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.
  {label,16}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{x,0},{atom,default}]}}.
    return.


{function, check, 2, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2407/next-probe/pair_flow.erl",
                     18}]}.
    {func_info,{atom,pair_flow},{atom,check},2}.
  {label,18}.
    {bif,map_get,{f,0},[{x,0},{x,1}],{x,0}}.
    return.


{function, adapt, 1, 20}.
  {label,19}.
    {line,[{location,"artifacts/beam-local/part-2407/next-probe/pair_flow.erl",
                     19}]}.
    {func_info,{atom,pair_flow},{atom,adapt},1}.
  {label,20}.
    {gc_bif,map_size,{f,0},1,[{x,0}],{x,0}}.
    return.


{function, finish, 3, 22}.
  {label,21}.
    {line,[{location,"artifacts/beam-local/part-2407/next-probe/pair_flow.erl",
                     20}]}.
    {func_info,{atom,pair_flow},{atom,finish},3}.
  {label,22}.
    {'%',{var_info,{x,1},[{type,{t_integer,{0,288230376151711743}}}]}}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    return.


{function, module_info, 0, 24}.
  {label,23}.
    {line,[]}.
    {func_info,{atom,pair_flow},{atom,module_info},0}.
  {label,24}.
    {move,{atom,pair_flow},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 26}.
  {label,25}.
    {line,[]}.
    {func_info,{atom,pair_flow},{atom,module_info},1}.
  {label,26}.
    {move,{x,0},{x,1}}.
    {move,{atom,pair_flow},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
