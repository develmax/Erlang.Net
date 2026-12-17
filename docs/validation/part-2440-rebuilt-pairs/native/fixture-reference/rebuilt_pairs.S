{module, rebuilt_pairs}.  %% version = 0

{exports, [{bound,2},
           {checked,2},
           {module_info,0},
           {module_info,1},
           {run,2},
           {swapped,2}]}.

{attributes, []}.

{labels, 22}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2440/next-probe/rebuilt_pairs.erl",
                     3}]}.
    {func_info,{atom,rebuilt_pairs},{atom,run},2}.
  {label,2}.
    {test,is_nonempty_list,{f,3},[{x,0}]}.
    {allocate,2,2}.
    {move,{x,1},{y,1}}.
    {get_list,{x,0},{x,0},{y,0}}.
    {move,nil,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2440/next-probe/rebuilt_pairs.erl",
                     5}]}.
    {call,2,{f,15}}. % split/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{2 => nil}}}]}}.
    {test_heap,2,1}.
    {put_list,{x,0},{y,1},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,2},2}. % run/2
  {label,3}.
    {test,is_nil,{f,1},[{x,0}]}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{atom,done},{x,1}]}}.
    return.


{function, swapped, 2, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2440/next-probe/rebuilt_pairs.erl",
                     7}]}.
    {func_info,{atom,rebuilt_pairs},{atom,swapped},2}.
  {label,5}.
    {test,is_nonempty_list,{f,6},[{x,0}]}.
    {allocate,2,2}.
    {move,{x,1},{y,1}}.
    {get_list,{x,0},{x,0},{y,0}}.
    {move,nil,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2440/next-probe/rebuilt_pairs.erl",
                     9}]}.
    {call,2,{f,15}}. % split/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{2 => nil}}}]}}.
    {test_heap,5,1}.
    {get_tuple_element,{x,0},0,{x,0}}.
    {put_tuple2,{x,0},{list,[nil,{x,0}]}}.
    {put_list,{x,0},{y,1},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,5},2}. % swapped/2
  {label,6}.
    {test,is_nil,{f,4},[{x,0}]}.
    {move,{x,1},{x,0}}.
    return.


{function, checked, 2, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2440/next-probe/rebuilt_pairs.erl",
                     11}]}.
    {func_info,{atom,rebuilt_pairs},{atom,checked},2}.
  {label,8}.
    {test,is_nonempty_list,{f,9},[{x,0}]}.
    {allocate,2,2}.
    {move,{x,1},{y,1}}.
    {get_list,{x,0},{x,0},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2440/next-probe/rebuilt_pairs.erl",
                     13}]}.
    {call,1,{f,17}}. % unknown/1
    {test,is_tuple,{f,10},[{x,0}]}.
    {test,test_arity,{f,10},[{x,0},2]}.
    {test_heap,2,1}.
    {put_list,{x,0},{y,1},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,8},2}. % checked/2
  {label,9}.
    {test,is_nil,{f,7},[{x,0}]}.
    {move,{x,1},{x,0}}.
    return.
  {label,10}.
    {badmatch,{x,0}}.


{function, bound, 2, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2440/next-probe/rebuilt_pairs.erl",
                     15}]}.
    {func_info,{atom,rebuilt_pairs},{atom,bound},2}.
  {label,12}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {move,nil,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2440/next-probe/rebuilt_pairs.erl",
                     16}]}.
    {call,2,{f,15}}. % split/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{2 => nil}}}]}}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,13},[{x,1},{y,0}]}.
    {test_heap,5,0}.
    {put_tuple2,{x,0},{list,[{y,0},nil]}}.
    {put_list,{x,0},nil,{x,0}}.
    {deallocate,1}.
    return.
  {label,13}.
    {badmatch,{x,0}}.


{function, split, 2, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2440/next-probe/rebuilt_pairs.erl",
                     18}]}.
    {func_info,{atom,rebuilt_pairs},{atom,split},2}.
  {label,15}.
    {'%',{var_info,{x,1},[{type,nil}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{x,0},nil]}}.
    return.


{function, unknown, 1, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2440/next-probe/rebuilt_pairs.erl",
                     19}]}.
    {func_info,{atom,rebuilt_pairs},{atom,unknown},1}.
  {label,17}.
    return.


{function, module_info, 0, 19}.
  {label,18}.
    {line,[]}.
    {func_info,{atom,rebuilt_pairs},{atom,module_info},0}.
  {label,19}.
    {move,{atom,rebuilt_pairs},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 21}.
  {label,20}.
    {line,[]}.
    {func_info,{atom,rebuilt_pairs},{atom,module_info},1}.
  {label,21}.
    {move,{x,0},{x,1}}.
    {move,{atom,rebuilt_pairs},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
