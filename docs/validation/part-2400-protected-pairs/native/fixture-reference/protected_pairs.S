{module, protected_pairs}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{route,1}]}.

{attributes, []}.

{labels, 18}.


{function, route, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2399/next-probe/protected_pairs.erl",
                     3}]}.
    {func_info,{atom,protected_pairs},{atom,route},1}.
  {label,2}.
    {test,is_tuple,{f,1},[{x,0}]}.
    {test,test_arity,{f,1},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {select_val,{x,1},{f,7},{list,[{atom,convert},{f,5},{atom,raw},{f,3}]}}.
  {label,3}.
    {test,is_map,{f,4},[{x,2}]}.
    {allocate,0,3}.
    {move,{x,2},{x,0}}.
    {line,[{scope,[3]},
           {location,"artifacts/beam-local/part-2399/next-probe/protected_pairs.erl",
                     8}]}.
    {call_ext,1,{extfunc,maps,to_list,1}}.
    {call_last,1,{f,9},0}. % wrap/1
  {label,4}.
    {move,{x,2},{x,0}}.
    {call_only,1,{f,9}}. % wrap/1
  {label,5}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {'try',{y,1},{f,6}}.
    {move,{x,2},{x,0}}.
    {line,[{scope,[3]},
           {location,"artifacts/beam-local/part-2399/next-probe/protected_pairs.erl",
                     4}]}.
    {call_ext,1,{extfunc,erlang,binary_to_term,1}}.
    {try_end,{y,1}}.
    {move,{x,0},{x,1}}.
    {trim,2,0}.
    {move,{atom,result},{x,0}}.
    {line,[{scope,[3]},
           {location,"artifacts/beam-local/part-2399/next-probe/protected_pairs.erl",
                     5}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{atom,true},{x,1}}.
    {move,{atom,done},{x,0}}.
    {call_ext_last,2,{extfunc,erlang,put,2},0}.
  {label,6}.
    {try_case,{y,1}}.
    {move,{y,0},{x,0}}.
    {call_ext_last,1,{extfunc,erlang,term_to_binary,1},2}.
  {label,7}.
    {test,is_list,{f,1},[{x,1}]}.
    {test,is_list,{f,1},[{x,2}]}.
    {allocate,1,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{x,0}}.
    {move,{literal,"!"},{x,1}}.
    {line,[{scope,[3]},
           {location,"artifacts/beam-local/part-2399/next-probe/protected_pairs.erl",
                     11}]}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {move,{x,0},{x,1}}.
    {move,{atom,header},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,0},{x,0}}.
    {trim,1,0}.
    {line,[{scope,[3]},
           {location,"artifacts/beam-local/part-2399/next-probe/protected_pairs.erl",
                     12}]}.
    {call,1,{f,15}}. % '-route/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,nil}]}}.
    {move,{atom,finished},{x,0}}.
    {deallocate,0}.
    return.


{function, wrap, 1, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2399/next-probe/protected_pairs.erl",
                     14}]}.
    {func_info,{atom,protected_pairs},{atom,wrap},1}.
  {label,9}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,wrapped},{x,0}]}}.
    return.


{function, module_info, 0, 11}.
  {label,10}.
    {line,[]}.
    {func_info,{atom,protected_pairs},{atom,module_info},0}.
  {label,11}.
    {move,{atom,protected_pairs},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 13}.
  {label,12}.
    {line,[]}.
    {func_info,{atom,protected_pairs},{atom,module_info},1}.
  {label,13}.
    {move,{x,0},{x,1}}.
    {move,{atom,protected_pairs},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-route/1-lc$^0/1-0-', 1, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2399/next-probe/protected_pairs.erl",
                     12}]}.
    {func_info,{atom,protected_pairs},{atom,'-route/1-lc$^0/1-0-'},1}.
  {label,15}.
    {test,is_nonempty_list,{f,16},[{x,0}]}.
    {allocate,2,1}.
    {get_list,{x,0},{y,1},{y,0}}.
    {move,{atom,true},{x,1}}.
    {move,{atom,step},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,1},{x,1}}.
    {move,{y,0},{y,1}}.
    {trim,1,1}.
    {move,{atom,last},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,0},{x,0}}.
    {call_last,1,{f,15},1}. % '-route/1-lc$^0/1-0-'/1
  {label,16}.
    {test,is_nil,{f,17},[{x,0}]}.
    return.
  {label,17}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
