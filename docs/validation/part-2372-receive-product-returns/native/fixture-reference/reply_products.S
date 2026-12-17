{module, reply_products}.  %% version = 0

{exports, [{hold,2},{mixed,2},{module_info,0},{module_info,1},{split,2}]}.

{attributes, []}.

{labels, 33}.


{function, hold, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2372/reply_products.erl",3}]}.
    {func_info,{atom,reply_products},{atom,hold},2}.
  {label,2}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{atom,false},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2372/reply_products.erl",4}]}.
    {call_ext,2,{extfunc,persistent_term,get,2}}.
    {select_val,{x,0},{f,6},{list,[{atom,false},{f,4},{atom,true},{f,3}]}}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2372/reply_products.erl",7}]}.
    {call_ext,0,{extfunc,queue,new,0}}.
    {move,{atom,hard},{x,2}}.
    {move,{y,0},{x,3}}.
    {move,{y,1},{x,1}}.
    {trim,1,1}.
    {call,4,{f,19}}. % work/4
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {swap,{y,0},{x,0}}.
    {move,{atom,check},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2372/reply_products.erl",8}]}.
    {call_ext,2,{extfunc,persistent_term,get,2}}.
    {test,is_eq_exact,{f,5},[{x,0},{atom,true}]}.
    {test_heap,6,0}.
    {get_tuple_element,{y,0},0,{x,0}}.
    {get_tuple_element,{y,0},1,{x,1}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    {deallocate,1}.
    return.
  {label,4}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{literal,{skip,none}},{y,0}]}}.
    {deallocate,2}.
    return.
  {label,5}.
    {badmatch,{x,0}}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2372/reply_products.erl",4}]}.
    {case_end,{x,0}}.


{function, split, 2, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2372/reply_products.erl",11}]}.
    {func_info,{atom,reply_products},{atom,split},2}.
  {label,8}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{atom,false},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2372/reply_products.erl",12}]}.
    {call_ext,2,{extfunc,persistent_term,get,2}}.
    {select_val,{x,0},{f,11},{list,[{atom,false},{f,10},{atom,true},{f,9}]}}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2372/reply_products.erl",15}]}.
    {call_ext,0,{extfunc,queue,new,0}}.
    {move,{atom,soft},{x,2}}.
    {move,{y,0},{x,3}}.
    {move,{y,1},{x,1}}.
    {init_yregs,{list,[{y,0}]}}.
    {call,4,{f,19}}. % work/4
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{y,0}}.
    {move,{y,1},{x,0}}.
    {move,{y,0},{y,1}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2372/reply_products.erl",16}]}.
    {call_ext,2,{extfunc,persistent_term,get,2}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{x,0},{y,0}]}}.
    {deallocate,1}.
    return.
  {label,10}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{atom,skip},{y,0}]}}.
    {deallocate,2}.
    return.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2372/reply_products.erl",12}]}.
    {case_end,{x,0}}.


{function, mixed, 2, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2372/reply_products.erl",18}]}.
    {func_info,{atom,reply_products},{atom,mixed},2}.
  {label,13}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{atom,false},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2372/reply_products.erl",19}]}.
    {call_ext,2,{extfunc,persistent_term,get,2}}.
    {select_val,{x,0},{f,17},{list,[{atom,false},{f,15},{atom,true},{f,14}]}}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2372/reply_products.erl",22}]}.
    {call_ext,0,{extfunc,queue,new,0}}.
    {move,{atom,soft},{x,2}}.
    {move,{y,0},{x,3}}.
    {move,{y,1},{x,1}}.
    {init_yregs,{list,[{y,0}]}}.
    {call,4,{f,25}}. % open/4
    {'%',{var_info,{x,0},
                   [{type,{t_union,{t_atom,[timeout]},
                                   none,none,
                                   {t_tuple,2,true,#{}},
                                   none,none}}]}}.
    {test,is_tuple,
          {f,16},
          [{tr,{x,0},
               {t_union,{t_atom,[timeout]},
                        none,none,
                        {t_tuple,2,true,#{}},
                        none,none}}]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{y,0}}.
    {move,{y,1},{x,0}}.
    {move,{y,0},{y,1}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2372/reply_products.erl",23}]}.
    {call_ext,2,{extfunc,persistent_term,get,2}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{x,0},{y,0}]}}.
    {deallocate,1}.
    return.
  {label,15}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{atom,skip},{y,0}]}}.
    {deallocate,2}.
    return.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2372/reply_products.erl",22}]}.
    {badmatch,{atom,timeout}}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2372/reply_products.erl",19}]}.
    {case_end,{x,0}}.


{function, work, 4, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2372/reply_products.erl",25}]}.
    {func_info,{atom,reply_products},{atom,work},4}.
  {label,19}.
    {'%',{var_info,{x,2},[{type,{t_atom,[hard,soft]}}]}}.
    {allocate,4,4}.
    {move,{x,3},{y,0}}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {move,{x,0},{y,3}}.
  {label,20}.
    {loop_rec,{f,23},{x,0}}.
    {test,is_tuple,{f,21},[{x,0}]}.
    {test,is_tagged_tuple,
          {f,22},
          [{tr,{x,0},{t_tuple,0,false,#{}}},2,{atom,deliver}]}.
    {test_heap,3,1}.
    {get_tuple_element,{x,0},1,{x,0}}.
    remove_message.
    {put_tuple2,{x,0},{list,[{x,0},{y,0}]}}.
    {deallocate,4}.
    return.
  {label,21}.
    {test,is_eq_exact,{f,22},[{x,0},{atom,again}]}.
    remove_message.
    {move,{y,0},{x,3}}.
    {move,{y,1},{x,2}}.
    {move,{y,2},{x,1}}.
    {move,{y,3},{x,0}}.
    {call_last,4,{f,19},4}. % work/4
  {label,22}.
    {loop_rec_end,{f,20}}.
  {label,23}.
    timeout.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{y,1},{y,0}]}}.
    {deallocate,4}.
    return.


{function, open, 4, 25}.
  {label,24}.
    {line,[{location,"artifacts/beam-local/part-2372/reply_products.erl",31}]}.
    {func_info,{atom,reply_products},{atom,open},4}.
  {label,25}.
    {'%',{var_info,{x,2},[{type,{t_atom,[soft]}}]}}.
    {allocate,1,4}.
    {move,{x,3},{y,0}}.
  {label,26}.
    {loop_rec,{f,28},{x,0}}.
    {test,is_tagged_tuple,{f,27},[{x,0},2,{atom,deliver}]}.
    {test_heap,3,1}.
    {get_tuple_element,{x,0},1,{x,0}}.
    remove_message.
    {put_tuple2,{x,0},{list,[{x,0},{y,0}]}}.
    {deallocate,1}.
    return.
  {label,27}.
    {loop_rec_end,{f,26}}.
  {label,28}.
    timeout.
    {move,{atom,timeout},{x,0}}.
    {deallocate,1}.
    return.


{function, module_info, 0, 30}.
  {label,29}.
    {line,[]}.
    {func_info,{atom,reply_products},{atom,module_info},0}.
  {label,30}.
    {move,{atom,reply_products},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 32}.
  {label,31}.
    {line,[]}.
    {func_info,{atom,reply_products},{atom,module_info},1}.
  {label,32}.
    {move,{x,0},{x,1}}.
    {move,{atom,reply_products},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
