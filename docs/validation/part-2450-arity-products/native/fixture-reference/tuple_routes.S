{module, tuple_routes}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,2}]}.

{attributes, []}.

{labels, 22}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2450/next-probe/tuple_routes.erl",
                     4}]}.
    {func_info,{atom,tuple_routes},{atom,run},2}.
  {label,2}.
    {test,is_tagged_tuple,{f,3},[{x,1},3,{atom,report}]}.
    {move,{atom,pass},{x,0}}.
    return.
  {label,3}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2450/next-probe/tuple_routes.erl",
                     6}]}.
    {call_ext,0,{extfunc,erlang,now,0}}.
    {test,is_tuple,{f,13},[{y,0}]}.
    {select_tuple_arity,{tr,{y,0},{t_tuple,0,false,#{}}},
                        {f,13},
                        {list,[2,{f,12},3,{f,11},4,{f,8},5,{f,5},6,{f,4}]}}.
  {label,4}.
    {get_tuple_element,{y,0},0,{x,1}}.
    {test,is_eq_exact,{f,13},[{x,1},{atom,timed}]}.
    {test_heap,4,1}.
    {get_tuple_element,{y,0},3,{x,1}}.
    {get_tuple_element,{y,0},4,{x,2}}.
    {put_list,{x,2},nil,{x,2}}.
    {put_list,{x,1},{x,2},{x,6}}.
    {get_tuple_element,{y,0},1,{x,4}}.
    {get_tuple_element,{y,0},2,{x,5}}.
    {get_tuple_element,{y,0},5,{x,3}}.
    {move,{y,0},{x,1}}.
    {move,{x,0},{x,2}}.
    {move,{y,1},{x,0}}.
    {call_last,7,{f,15},2}. % emit/7
  {label,5}.
    {get_tuple_element,{y,0},0,{x,1}}.
    {get_tuple_element,{y,0},1,{x,2}}.
    {get_tuple_element,{y,0},2,{x,3}}.
    {get_tuple_element,{y,0},3,{x,4}}.
    {get_tuple_element,{y,0},4,{x,5}}.
    {select_val,{x,1},{f,13},{list,[{atom,entry},{f,7},{atom,timed},{f,6}]}}.
  {label,6}.
    {test_heap,2,6}.
    {put_list,{x,4},nil,{x,6}}.
    {move,{y,0},{x,1}}.
    {move,{x,2},{x,4}}.
    {move,{x,0},{x,2}}.
    {swap,{x,5},{x,3}}.
    {move,{y,1},{x,0}}.
    {call_last,7,{f,15},2}. % emit/7
  {label,7}.
    {test_heap,4,6}.
    {put_list,{x,5},nil,{x,1}}.
    {put_list,{x,4},{x,1},{x,6}}.
    {move,{x,2},{x,4}}.
    {move,{x,0},{x,2}}.
    {move,{y,0},{x,1}}.
    {move,{x,3},{x,5}}.
    {move,{x,0},{x,3}}.
    {move,{y,1},{x,0}}.
    {call_last,7,{f,15},2}. % emit/7
  {label,8}.
    {get_tuple_element,{y,0},0,{x,1}}.
    {get_tuple_element,{y,0},1,{x,2}}.
    {get_tuple_element,{y,0},2,{x,3}}.
    {get_tuple_element,{y,0},3,{x,4}}.
    {select_val,{x,1},{f,13},{list,[{atom,brief},{f,10},{atom,entry},{f,9}]}}.
  {label,9}.
    {test_heap,2,5}.
    {put_list,{x,4},nil,{x,6}}.
    {move,{x,2},{x,4}}.
    {move,{x,0},{x,2}}.
    {move,{y,0},{x,1}}.
    {move,{x,3},{x,5}}.
    {move,{x,0},{x,3}}.
    {move,{y,1},{x,0}}.
    {call_last,7,{f,15},2}. % emit/7
  {label,10}.
    {move,{x,0},{x,1}}.
    {swap,{x,2},{x,3}}.
    {swap,{x,4},{x,2}}.
    {move,{y,0},{x,0}}.
    {call_last,5,{f,17},2}. % summary/5
  {label,11}.
    {get_tuple_element,{y,0},0,{x,1}}.
    {test,is_eq_exact,{f,13},[{x,1},{atom,brief}]}.
    {get_tuple_element,{y,0},1,{x,3}}.
    {get_tuple_element,{y,0},2,{x,4}}.
    {move,{x,0},{x,1}}.
    {move,{x,0},{x,2}}.
    {move,{y,0},{x,0}}.
    {call_last,5,{f,17},2}. % summary/5
  {label,12}.
    {get_tuple_element,{y,0},0,{x,1}}.
    {test,is_eq_exact,{f,13},[{x,1},{atom,skipped}]}.
    {test_heap,11,1}.
    {put_list,{y,0},nil,{x,1}}.
    {put_list,{literal,{level,4}},{x,1},{x,1}}.
    {put_tuple2,{x,0},{list,[{atom,report},{x,0},{x,1}]}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    {deallocate,2}.
    return.
  {label,13}.
    {test_heap,4,0}.
    {put_list,{y,0},nil,{x,0}}.
    {put_list,{atom,failed},{x,0},{x,1}}.
    {trim,2,0}.
    {move,{atom,missing},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2450/next-probe/tuple_routes.erl",
                     17}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{atom,false},{x,0}}.
    {deallocate,0}.
    return.


{function, emit, 7, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2450/next-probe/tuple_routes.erl",
                     19}]}.
    {func_info,{atom,tuple_routes},{atom,emit},7}.
  {label,15}.
    {'%',
        {var_info,
            {x,1},
            [{type,
                 {t_union,none,none,none,
                     [{{4,{t_atom,[entry]}},
                       {t_tuple,4,true,#{1 => {t_atom,[entry]}}}},
                      {{5,{t_atom,[entry]}},
                       {t_tuple,5,true,#{1 => {t_atom,[entry]}}}},
                      {{5,{t_atom,[timed]}},
                       {t_tuple,5,true,#{1 => {t_atom,[timed]}}}},
                      {{6,{t_atom,[timed]}},
                       {t_tuple,6,true,#{1 => {t_atom,[timed]}}}}],
                     none,none}}]}}.
    {'%',{var_info,{x,6},[{type,{t_cons,any,nil}}]}}.
    {test_heap,8,7}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2},{x,3},{x,4},{x,5},{x,6}]}}.
    return.


{function, summary, 5, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2450/next-probe/tuple_routes.erl",
                     20}]}.
    {func_info,{atom,tuple_routes},{atom,summary},5}.
  {label,17}.
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,none,none,none,
                     [{{3,{t_atom,[brief]}},
                       {t_tuple,3,true,#{1 => {t_atom,[brief]}}}},
                      {{4,{t_atom,[brief]}},
                       {t_tuple,4,true,#{1 => {t_atom,[brief]}}}}],
                     none,none}}]}}.
    {test_heap,6,5}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2},{x,3},{x,4}]}}.
    return.


{function, module_info, 0, 19}.
  {label,18}.
    {line,[]}.
    {func_info,{atom,tuple_routes},{atom,module_info},0}.
  {label,19}.
    {move,{atom,tuple_routes},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 21}.
  {label,20}.
    {line,[]}.
    {func_info,{atom,tuple_routes},{atom,module_info},1}.
  {label,21}.
    {move,{x,0},{x,1}}.
    {move,{atom,tuple_routes},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
