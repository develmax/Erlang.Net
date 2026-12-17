{module, tuple_origin}.  %% version = 0

{exports, [{emit,1},
           {emit,2},
           {exit_with,1},
           {forward,2},
           {later,1},
           {mixed,1},
           {module_info,0},
           {module_info,1},
           {public,1},
           {read,1},
           {repeat,1},
           {run,2}]}.

{attributes, []}.

{labels, 44}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2447/extended/tuple_origin.erl",
                     3}]}.
    {func_info,{atom,tuple_origin},{atom,run},2}.
  {label,2}.
    {test,is_atom,{f,1},[{x,0}]}.
    {test_heap,4,2}.
    {put_tuple2,{x,0},{list,[{x,0},{atom,old},{integer,7}]}}.
    {select_val,{x,1},{f,5},{list,[{atom,a},{f,4},{atom,b},{f,3}]}}.
  {label,3}.
    {call_only,2,{f,10}}. % with_extra/2
  {label,4}.
    {call_only,1,{f,7}}. % bare/1
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2447/extended/tuple_origin.erl",
                     5}]}.
    {case_end,{x,1}}.


{function, bare, 1, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2447/extended/tuple_origin.erl",
                     6}]}.
    {func_info,{atom,tuple_origin},{atom,bare},1}.
  {label,7}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,any},
                                     2 => {t_atom,[new,old]},
                                     3 => {t_integer,{7,7}}}}}]}}.
    {get_tuple_element,{x,0},0,{x,0}}.
    {test,is_eq_exact,{f,8},[{tr,{x,0},{t_atom,any}},{atom,special}]}.
    {move,{literal,{ok,idle}},{x,0}}.
    return.
  {label,8}.
    {test_heap,4,1}.
    {put_tuple2,{x,0},{list,[{x,0},{atom,new},{integer,7}]}}.
    {line,[{location,"artifacts/beam-local/part-2447/extended/tuple_origin.erl",
                     7}]}.
    {call_ext_only,1,{extfunc,tuple_origin,emit,1}}.


{function, with_extra, 2, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2447/extended/tuple_origin.erl",
                     8}]}.
    {func_info,{atom,tuple_origin},{atom,with_extra},2}.
  {label,10}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,any},
                                     2 => {t_atom,[old]},
                                     3 => {t_integer,{7,7}}}}}]}}.
    {'%',{var_info,{x,1},[{type,{t_atom,[b]}}]}}.
    {get_tuple_element,{x,0},0,{x,0}}.
    {test,is_eq_exact,{f,11},[{tr,{x,0},{t_atom,any}},{atom,special}]}.
    {move,{literal,{ok,idle}},{x,0}}.
    return.
  {label,11}.
    {test_heap,4,2}.
    {put_tuple2,{x,0},{list,[{x,0},{atom,other},{integer,7}]}}.
    {line,[{location,"artifacts/beam-local/part-2447/extended/tuple_origin.erl",
                     9}]}.
    {call_ext_only,2,{extfunc,tuple_origin,emit,2}}.


{function, forward, 2, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2447/extended/tuple_origin.erl",
                     10}]}.
    {func_info,{atom,tuple_origin},{atom,forward},2}.
  {label,13}.
    {test,is_atom,{f,12},[{x,0}]}.
    {test_heap,4,2}.
    {put_tuple2,{x,0},{list,[{x,0},{atom,old},{x,1}]}}.
    {call_only,1,{f,15}}. % varied/1


{function, varied, 1, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2447/extended/tuple_origin.erl",
                     13}]}.
    {func_info,{atom,tuple_origin},{atom,varied},1}.
  {label,15}.
    {test,is_tuple,{f,14},[{x,0}]}.
    {test,test_arity,{f,14},[{x,0},3]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,16},[{x,1},{atom,special}]}.
    {move,{literal,{ok,idle}},{x,0}}.
    return.
  {label,16}.
    {test_heap,4,2}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {put_tuple2,{x,0},{list,[{x,1},{atom,new},{x,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2447/extended/tuple_origin.erl",
                     14}]}.
    {call_ext_only,1,{extfunc,tuple_origin,emit,1}}.


{function, mixed, 1, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2447/extended/tuple_origin.erl",
                     15}]}.
    {func_info,{atom,tuple_origin},{atom,mixed},1}.
  {label,18}.
    {call_only,1,{f,15}}. % varied/1


{function, public, 1, 20}.
  {label,19}.
    {line,[{location,"artifacts/beam-local/part-2447/extended/tuple_origin.erl",
                     16}]}.
    {func_info,{atom,tuple_origin},{atom,public},1}.
  {label,20}.
    {test,is_tuple,{f,19},[{x,0}]}.
    {test,test_arity,{f,19},[{x,0},3]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,21},[{x,1},{atom,special}]}.
    {move,{literal,{ok,idle}},{x,0}}.
    return.
  {label,21}.
    {test_heap,4,2}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {put_tuple2,{x,0},{list,[{x,1},{atom,new},{x,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2447/extended/tuple_origin.erl",
                     17}]}.
    {call_ext_only,1,{extfunc,tuple_origin,emit,1}}.


{function, emit, 1, 23}.
  {label,22}.
    {line,[{location,"artifacts/beam-local/part-2447/extended/tuple_origin.erl",
                     18}]}.
    {func_info,{atom,tuple_origin},{atom,emit},1}.
  {label,23}.
    return.


{function, emit, 2, 25}.
  {label,24}.
    {line,[{location,"artifacts/beam-local/part-2447/extended/tuple_origin.erl",
                     19}]}.
    {func_info,{atom,tuple_origin},{atom,emit},2}.
  {label,25}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, later, 1, 27}.
  {label,26}.
    {line,[{location,"artifacts/beam-local/part-2447/extended/tuple_origin.erl",
                     20}]}.
    {func_info,{atom,tuple_origin},{atom,later},1}.
  {label,27}.
    {test,is_atom,{f,26},[{x,0}]}.
    {allocate_heap,0,4,1}.
    {put_tuple2,{x,0},{list,[{x,0},{atom,new},{integer,7}]}}.
    {line,[{location,"artifacts/beam-local/part-2447/extended/tuple_origin.erl",
                     22}]}.
    {call,1,{f,7}}. % bare/1
    {move,{atom,done},{x,0}}.
    {deallocate,0}.
    return.


{function, exit_with, 1, 29}.
  {label,28}.
    {line,[{location,"artifacts/beam-local/part-2447/extended/tuple_origin.erl",
                     24}]}.
    {func_info,{atom,tuple_origin},{atom,exit_with},1}.
  {label,29}.
    {test,is_tuple,{f,28},[{x,0}]}.
    {test,test_arity,{f,28},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {select_val,{x,1},{f,28},{list,[{atom,bad},{f,31},{atom,good},{f,30}]}}.
  {label,30}.
    {move,{atom,ok},{x,0}}.
    return.
  {label,31}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {call_ext_only,1,{extfunc,erlang,exit,1}}.


{function, read, 1, 33}.
  {label,32}.
    {line,[{location,"artifacts/beam-local/part-2447/extended/tuple_origin.erl",
                     26}]}.
    {func_info,{atom,tuple_origin},{atom,read},1}.
  {label,33}.
    {test,is_tuple,{f,32},[{x,0}]}.
    {test,test_arity,{f,32},[{x,0},3]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {select_val,{x,1},
                {f,32},
                {list,[{atom,found},{f,35},{atom,missing},{f,34}]}}.
  {label,34}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {call_ext_only,1,{extfunc,erlang,throw,1}}.
  {label,35}.
    {move,{atom,present},{x,0}}.
    return.


{function, repeat, 1, 37}.
  {label,36}.
    {line,[{location,"artifacts/beam-local/part-2447/extended/tuple_origin.erl",
                     28}]}.
    {func_info,{atom,tuple_origin},{atom,repeat},1}.
  {label,37}.
    {test,is_tuple,{f,36},[{x,0}]}.
    {test,test_arity,{f,36},[{x,0},3]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {select_val,{x,1},{f,36},{list,[{atom,error},{f,39},{atom,ok},{f,38}]}}.
  {label,38}.
    {move,{atom,ok},{x,0}}.
    return.
  {label,39}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {get_tuple_element,{x,0},2,{x,2}}.
    {test,is_eq_exact,{f,36},[{x,2},{x,1}]}.
    {move,{x,1},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,exit,1}}.


{function, module_info, 0, 41}.
  {label,40}.
    {line,[]}.
    {func_info,{atom,tuple_origin},{atom,module_info},0}.
  {label,41}.
    {move,{atom,tuple_origin},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 43}.
  {label,42}.
    {line,[]}.
    {func_info,{atom,tuple_origin},{atom,module_info},1}.
  {label,43}.
    {move,{x,0},{x,1}}.
    {move,{atom,tuple_origin},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
