{module, keyed_actions}.  %% version = 0

{exports, [{fold,2},{module_info,0},{module_info,1},{run,3},{step,2}]}.

{attributes, []}.

{labels, 22}.


{function, run, 3, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2468/next-probe/keyed_actions.erl",
                     3}]}.
    {func_info,{atom,keyed_actions},{atom,run},3}.
  {label,2}.
    {allocate,3,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {move,{integer,1},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2468/next-probe/keyed_actions.erl",
                     4}]}.
    {call_ext,3,{extfunc,lists,keysearch,3}}.
    {test,is_tuple,{f,4},[{x,0}]}.
    {test,is_tagged_tuple,
          {f,5},
          [{tr,{x,0},{t_tuple,0,false,#{}}},2,{atom,value}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {test,is_tuple,{f,5},[{x,1}]}.
    {test,test_arity,{f,5},[{x,1},2]}.
    {get_tuple_element,{x,1},1,{x,0}}.
    {test,is_eq_exact,{f,3},[{x,0},{y,1}]}.
    {move,{y,0},{x,0}}.
    {deallocate,3}.
    return.
  {label,3}.
    {test_heap,3,0}.
    {put_tuple2,{x,3},{list,[{y,2},{y,1}]}}.
    {move,{integer,1},{x,1}}.
    {move,{y,0},{x,2}}.
    {move,{y,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2468/next-probe/keyed_actions.erl",
                     7}]}.
    {call_ext_last,4,{extfunc,lists,keyreplace,4},3}.
  {label,4}.
    {test,is_eq_exact,{f,5},[{x,0},{atom,false}]}.
    {test_heap,5,0}.
    {put_tuple2,{x,0},{list,[{y,2},{y,1}]}}.
    {put_list,{x,0},nil,{x,1}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2468/next-probe/keyed_actions.erl",
                     5}]}.
    {call_ext_last,2,{extfunc,erlang,'++',2},3}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2468/next-probe/keyed_actions.erl",
                     4}]}.
    {case_end,{x,0}}.


{function, fold, 2, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2468/next-probe/keyed_actions.erl",
                     9}]}.
    {func_info,{atom,keyed_actions},{atom,fold},2}.
  {label,7}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},2}.
    {move,{x,0},{x,2}}.
    {make_fun3,{f,18},0,0,{x,0},{list,[]}}.
    {line,[{location,"artifacts/beam-local/part-2468/next-probe/keyed_actions.erl",
                     14}]}.
    {call_ext_only,3,{extfunc,lists,foldl,3}}.


{function, step, 2, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2468/next-probe/keyed_actions.erl",
                     15}]}.
    {func_info,{atom,keyed_actions},{atom,step},2}.
  {label,9}.
    {test,is_tuple,{f,10},[{x,0}]}.
    {test,test_arity,{f,10},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,2}}.
    {test,is_ne_exact,{f,10},[{x,2},{atom,skip}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {swap,{x,1},{x,2}}.
    {swap,{x,0},{x,1}}.
    {call_only,3,{f,2}}. % run/3
  {label,10}.
    {select_val,{x,0},
                {f,12},
                {list,[{atom,reserved},{f,11},{atom,unsupported},{f,11}]}}.
  {label,11}.
    {test_heap,8,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,item},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,invalid},{x,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2468/next-probe/keyed_actions.erl",
                     17}]}.
    {call_ext_only,1,{extfunc,erlang,exit,1}}.
  {label,12}.
    {test_heap,2,2}.
    {put_list,{x,0},nil,{x,0}}.
    {swap,{x,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2468/next-probe/keyed_actions.erl",
                     16}]}.
    {call_ext_only,2,{extfunc,erlang,'++',2}}.


{function, module_info, 0, 14}.
  {label,13}.
    {line,[]}.
    {func_info,{atom,keyed_actions},{atom,module_info},0}.
  {label,14}.
    {move,{atom,keyed_actions},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 16}.
  {label,15}.
    {line,[]}.
    {func_info,{atom,keyed_actions},{atom,module_info},1}.
  {label,16}.
    {move,{x,0},{x,1}}.
    {move,{atom,keyed_actions},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-fold/2-fun-0-', 2, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2468/next-probe/keyed_actions.erl",
                     10}]}.
    {func_info,{atom,keyed_actions},{atom,'-fold/2-fun-0-'},2}.
  {label,18}.
    {test,is_tuple,{f,19},[{x,0}]}.
    {test,test_arity,{f,19},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,2}}.
    {test,is_ne_exact,{f,19},[{x,2},{atom,skip}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {swap,{x,1},{x,2}}.
    {swap,{x,0},{x,1}}.
    {call_only,3,{f,2}}. % run/3
  {label,19}.
    {select_val,{x,0},
                {f,21},
                {list,[{atom,reserved},{f,20},{atom,unsupported},{f,20}]}}.
  {label,20}.
    {test_heap,8,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,item},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,invalid},{x,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2468/next-probe/keyed_actions.erl",
                     12}]}.
    {call_ext_only,1,{extfunc,erlang,exit,1}}.
  {label,21}.
    {test_heap,2,2}.
    {put_list,{x,0},nil,{x,0}}.
    {swap,{x,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2468/next-probe/keyed_actions.erl",
                     11}]}.
    {call_ext_only,2,{extfunc,erlang,'++',2}}.
