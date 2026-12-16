{module, nested_lookup}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{open,3},{run,3}]}.

{attributes, []}.

{labels, 24}.


{function, run, 3, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2414/next-probe/nested_lookup.erl",
                     5}]}.
    {func_info,{atom,nested_lookup},{atom,run},3}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,0},3,{atom,info}]}.
    {call_only,3,{f,4}}. % route/3


{function, route, 3, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2414/next-probe/nested_lookup.erl",
                     6}]}.
    {func_info,{atom,nested_lookup},{atom,route},3}.
  {label,4}.
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{1 => {t_atom,[info]}}}}]}}.
    {test,is_tagged_tuple,{f,9},[{x,2},3,{atom,cfg}]}.
    {allocate,3,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {get_tuple_element,{x,2},1,{x,1}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2414/next-probe/nested_lookup.erl",
                     7}]}.
    {call_ext,2,{extfunc,proplists,get_value,2}}.
    {test,is_eq_exact,{f,5},[{x,0},{atom,undefined}]}.
    {test_heap,4,0}.
    {get_tuple_element,{y,0},2,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,skip},{atom,default},{x,0}]}}.
    {deallocate,3}.
    return.
  {label,5}.
    {get_tuple_element,{y,2},2,{x,1}}.
    {swap,{x,0},{x,1}}.
    {init_yregs,{list,[{y,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2414/next-probe/nested_lookup.erl",
                     10}]}.
    {call_ext,2,{extfunc,proplists,get_value,2}}.
    {test,is_tuple,{f,6},[{x,0}]}.
    {test,test_arity,{f,8},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{y,0}}.
    {test,is_ne_exact,{f,7},[{y,0},{atom,skip}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {move,{y,2},{x,0}}.
    {move,{y,0},{y,2}}.
    {trim,2,1}.
    {line,[{location,"artifacts/beam-local/part-2414/next-probe/nested_lookup.erl",
                     12}]}.
    {call,2,{f,19}}. % join/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 => {t_tuple,3,true,#{1 => {t_atom,[info]}}}}}}]}}.
    {test_heap,4,1}.
    {put_tuple2,{x,0},{list,[{y,0},{atom,chosen},{x,0}]}}.
    {deallocate,1}.
    return.
  {label,6}.
    {test,is_eq_exact,{f,8},[{x,0},{atom,undefined}]}.
  {label,7}.
    {test_heap,4,0}.
    {put_tuple2,{x,0},{list,[{atom,skip},{atom,default},{y,1}]}}.
    {deallocate,3}.
    return.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2414/next-probe/nested_lookup.erl",
                     10}]}.
    {case_end,{x,0}}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2414/next-probe/nested_lookup.erl",
                     7}]}.
    {badrecord,{x,2}}.


{function, open, 3, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2414/next-probe/nested_lookup.erl",
                     16}]}.
    {func_info,{atom,nested_lookup},{atom,open},3}.
  {label,11}.
    {test,is_tagged_tuple,{f,17},[{x,2},3,{atom,cfg}]}.
    {allocate,3,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {get_tuple_element,{x,2},1,{x,1}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2414/next-probe/nested_lookup.erl",
                     17}]}.
    {call_ext,2,{extfunc,proplists,get_value,2}}.
    {test,is_eq_exact,{f,12},[{x,0},{atom,undefined}]}.
    {test_heap,4,0}.
    {get_tuple_element,{y,0},2,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,skip},{atom,default},{x,0}]}}.
    {deallocate,3}.
    return.
  {label,12}.
    {test,is_tagged_tuple,{f,16},[{y,2},3,{atom,info}]}.
    {get_tuple_element,{y,2},2,{x,1}}.
    {swap,{x,0},{x,1}}.
    {init_yregs,{list,[{y,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2414/next-probe/nested_lookup.erl",
                     20}]}.
    {call_ext,2,{extfunc,proplists,get_value,2}}.
    {test,is_tuple,{f,13},[{x,0}]}.
    {test,test_arity,{f,15},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{y,0}}.
    {test,is_ne_exact,{f,14},[{y,0},{atom,skip}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {move,{y,2},{x,0}}.
    {move,{y,0},{y,2}}.
    {trim,2,1}.
    {line,[{location,"artifacts/beam-local/part-2414/next-probe/nested_lookup.erl",
                     22}]}.
    {call,2,{f,19}}. % join/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 => {t_tuple,3,true,#{1 => {t_atom,[info]}}}}}}]}}.
    {test_heap,4,1}.
    {put_tuple2,{x,0},{list,[{y,0},{atom,chosen},{x,0}]}}.
    {deallocate,1}.
    return.
  {label,13}.
    {test,is_eq_exact,{f,15},[{x,0},{atom,undefined}]}.
  {label,14}.
    {test_heap,4,0}.
    {put_tuple2,{x,0},{list,[{atom,skip},{atom,default},{y,1}]}}.
    {deallocate,3}.
    return.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2414/next-probe/nested_lookup.erl",
                     20}]}.
    {case_end,{x,0}}.
  {label,16}.
    {badrecord,{y,2}}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2414/next-probe/nested_lookup.erl",
                     17}]}.
    {badrecord,{x,2}}.


{function, join, 2, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2414/next-probe/nested_lookup.erl",
                     26}]}.
    {func_info,{atom,nested_lookup},{atom,join},2}.
  {label,19}.
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{1 => {t_atom,[info]}}}}]}}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, module_info, 0, 21}.
  {label,20}.
    {line,[]}.
    {func_info,{atom,nested_lookup},{atom,module_info},0}.
  {label,21}.
    {move,{atom,nested_lookup},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 23}.
  {label,22}.
    {line,[]}.
    {func_info,{atom,nested_lookup},{atom,module_info},1}.
  {label,23}.
    {move,{x,0},{x,1}}.
    {move,{atom,nested_lookup},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
