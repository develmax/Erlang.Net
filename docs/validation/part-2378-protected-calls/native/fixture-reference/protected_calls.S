{module, protected_calls}.  %% version = 0

{exports, [{call,3},{module_info,0},{module_info,1},{route,2},{unproved,1}]}.

{attributes, []}.

{labels, 19}.


{function, route, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2377/next-probe/protected_calls.erl",
                     3}]}.
    {func_info,{atom,protected_calls},{atom,route},2}.
  {label,2}.
    {test_heap,4,2}.
    {put_list,{x,1},nil,{x,1}}.
    {put_list,{x,0},{x,1},{x,0}}.
    {call_only,1,{f,4}}. % invoke/1


{function, invoke, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2377/next-probe/protected_calls.erl",
                     5}]}.
    {func_info,{atom,protected_calls},{atom,invoke},1}.
  {label,4}.
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {allocate,1,1}.
    {get_list,{x,0},{x,1},{x,0}}.
    {'try',{y,0},{f,5}}.
    {swap,{x,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2377/next-probe/protected_calls.erl",
                     6}]}.
    {call_ext,2,{extfunc,erlang,apply,2}}.
    {try_end,{y,0}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,value},{x,0}]}}.
    {deallocate,1}.
    return.
  {label,5}.
    {try_case,{y,0}}.
    {test,is_eq_exact,
          {f,6},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,throw}]}.
    {test,is_tuple,{f,6},[{x,1}]}.
    {test,test_arity,{f,6},[{x,1},2]}.
    {get_tuple_element,{x,1},0,{x,0}}.
    {test,is_eq_exact,{f,6},[{x,0},{literal,{tag}}]}.
    {get_tuple_element,{x,1},1,{x,0}}.
    {test,is_tuple,{f,6},[{x,0}]}.
    {test,test_arity,{f,6},[{x,0},1]}.
    {test_heap,3,1}.
    {get_tuple_element,{x,0},0,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,caught},{x,0}]}}.
    {deallocate,1}.
    return.
  {label,6}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.


{function, call, 3, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2377/next-probe/protected_calls.erl",
                     11}]}.
    {func_info,{atom,protected_calls},{atom,call},3}.
  {label,8}.
    {allocate,2,3}.
    {move,{x,1},{y,0}}.
    {'try',{y,1},{f,9}}.
    {swap,{x,1},{x,2}}.
    {line,[{location,"artifacts/beam-local/part-2377/next-probe/protected_calls.erl",
                     13}]}.
    {call_ext,3,{extfunc,lists,sublist,3}}.
    {try_end,{y,1}}.
    {deallocate,2}.
    return.
  {label,9}.
    {try_case,{y,1}}.
    {move,{x,1},{y,1}}.
    {test,is_eq_exact,
          {f,10},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
    {move,{x,2},{x,0}}.
    build_stacktrace.
    {test_heap,4,1}.
    {put_tuple2,{x,0},{list,[{y,1},{y,0},{x,0}]}}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2377/next-probe/protected_calls.erl",
                     16}]}.
    {call_ext_last,1,{extfunc,erlang,error,1},2}.
  {label,10}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.


{function, unproved, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2377/next-probe/protected_calls.erl",
                     18}]}.
    {func_info,{atom,protected_calls},{atom,unproved},1}.
  {label,12}.
    {test,is_nonempty_list,{f,11},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{x,1},{x,0}}.
    {'try',{y,0},{f,13}}.
    {swap,{x,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2377/next-probe/protected_calls.erl",
                     19}]}.
    {call_ext,2,{extfunc,erlang,apply,2}}.
    {try_end,{y,0}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,value},{x,0}]}}.
    {deallocate,1}.
    return.
  {label,13}.
    {try_case,{y,0}}.
    {test,is_eq_exact,
          {f,14},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,throw}]}.
    {test,is_tuple,{f,14},[{x,1}]}.
    {test,test_arity,{f,14},[{x,1},2]}.
    {get_tuple_element,{x,1},0,{x,0}}.
    {test,is_eq_exact,{f,14},[{x,0},{literal,{tag}}]}.
    {get_tuple_element,{x,1},1,{x,0}}.
    {test,is_tuple,{f,14},[{x,0}]}.
    {test,test_arity,{f,14},[{x,0},1]}.
    {test_heap,3,1}.
    {get_tuple_element,{x,0},0,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,caught},{x,0}]}}.
    {deallocate,1}.
    return.
  {label,14}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.


{function, module_info, 0, 16}.
  {label,15}.
    {line,[]}.
    {func_info,{atom,protected_calls},{atom,module_info},0}.
  {label,16}.
    {move,{atom,protected_calls},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 18}.
  {label,17}.
    {line,[]}.
    {func_info,{atom,protected_calls},{atom,module_info},1}.
  {label,18}.
    {move,{x,0},{x,1}}.
    {move,{atom,protected_calls},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
