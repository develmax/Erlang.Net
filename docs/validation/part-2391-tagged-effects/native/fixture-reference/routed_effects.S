{module, routed_effects}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{route,2}]}.

{attributes, []}.

{labels, 26}.


{function, route, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2390/next-probe/routed_effects.erl",
                     3}]}.
    {func_info,{atom,routed_effects},{atom,route},2}.
  {label,2}.
    {test,is_tuple,{f,9},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,9},
                        {list,[4,{f,4},5,{f,3}]}}.
  {label,3}.
    {get_tuple_element,{x,0},0,{x,2}}.
    {test,is_eq_exact,{f,9},[{x,2},{atom,long}]}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {test,is_atom,{f,9},[{x,2}]}.
    {get_tuple_element,{x,0},2,{x,3}}.
    {test,is_pid,{f,9},[{x,3}]}.
    {allocate,0,4}.
    {get_tuple_element,{x,0},3,{x,4}}.
    {get_tuple_element,{x,0},4,{x,0}}.
    {swap,{x,4},{x,2}}.
    {swap,{x,1},{x,4}}.
    {swap,{x,3},{x,1}}.
    {swap,{x,0},{x,3}}.
    {line,[{location,"artifacts/beam-local/part-2390/next-probe/routed_effects.erl",
                     16}]}.
    {call,5,{f,17}}. % all/5
    {'%',{var_info,{x,0},[{type,{t_cons,any,any}}]}}.
    {call_last,1,{f,21},0}. % finish/1
  {label,4}.
    {get_tuple_element,{x,0},0,{x,2}}.
    {get_tuple_element,{x,0},1,{x,3}}.
    {get_tuple_element,{x,0},2,{x,4}}.
    {get_tuple_element,{x,0},3,{x,0}}.
    {select_val,{x,2},
                {f,9},
                {list,[{atom,left},
                       {f,8},
                       {atom,note},
                       {f,7},
                       {atom,record},
                       {f,6},
                       {atom,right},
                       {f,5}]}}.
  {label,5}.
    {test,is_atom,{f,9},[{x,3}]}.
    {test,is_pid,{f,9},[{x,4}]}.
    {allocate,2,5}.
    {move,{x,4},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,3},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2390/next-probe/routed_effects.erl",
                     8}]}.
    {call,2,{f,13}}. % other/2
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_atom,[ok]},
                                     2 => {t_cons,any,any}}}}]}}.
    {test_heap,5,1}.
    {put_tuple2,{x,1},{list,[{atom,got},{atom,right},{atom,ok},{y,1}]}}.
    {move,{x,0},{y,1}}.
    {move,{y,0},{x,0}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2390/next-probe/routed_effects.erl",
                     9}]}.
    send.
    {get_tuple_element,{y,0},1,{x,0}}.
    {call_last,1,{f,21},1}. % finish/1
  {label,6}.
    {test,is_tuple,{f,9},[{x,3}]}.
    {test,test_arity,{f,9},[{x,3},2]}.
    {get_tuple_element,{x,3},0,{x,2}}.
    {test,is_atom,{f,9},[{x,2}]}.
    {get_tuple_element,{x,3},1,{x,3}}.
    {test,is_boolean,{f,9},[{x,3}]}.
    {test,is_pid,{f,9},[{x,4}]}.
    {allocate,2,5}.
    {move,{x,4},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,2},{x,0}}.
    {move,{x,1},{x,2}}.
    {move,{x,3},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2390/next-probe/routed_effects.erl",
                     12}]}.
    {call,3,{f,15}}. % update/3
    {'%',{var_info,{x,0},[{type,{t_cons,any,any}}]}}.
    {test_heap,5,1}.
    {put_tuple2,{x,1},{list,[{atom,got},{atom,record},{atom,done},{y,1}]}}.
    {move,{x,0},{y,1}}.
    {move,{y,0},{x,0}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2390/next-probe/routed_effects.erl",
                     13}]}.
    send.
    {move,{y,0},{x,0}}.
    {call_last,1,{f,21},1}. % finish/1
  {label,7}.
    {allocate,1,5}.
    {move,{x,1},{y,0}}.
    {move,{x,4},{x,1}}.
    {move,{x,0},{x,2}}.
    {move,{x,3},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2390/next-probe/routed_effects.erl",
                     19}]}.
    {call,3,{f,19}}. % note/3
    {move,{y,0},{x,0}}.
    {call_last,1,{f,21},1}. % finish/1
  {label,8}.
    {test,is_atom,{f,9},[{x,3}]}.
    {test,is_pid,{f,9},[{x,4}]}.
    {allocate,2,5}.
    {move,{x,4},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,3},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2390/next-probe/routed_effects.erl",
                     4}]}.
    {call,2,{f,11}}. % pair/2
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_atom,any},
                                     2 => {t_cons,any,any}}}}]}}.
    {test_heap,5,1}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {put_tuple2,{x,1},{list,[{atom,got},{atom,left},{x,1},{y,1}]}}.
    {move,{x,0},{y,1}}.
    {move,{y,0},{x,0}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2390/next-probe/routed_effects.erl",
                     5}]}.
    send.
    {get_tuple_element,{y,0},1,{x,0}}.
    {call_last,1,{f,21},1}. % finish/1
  {label,9}.
    {move,{x,1},{x,0}}.
    {call_only,1,{f,21}}. % finish/1


{function, pair, 2, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2390/next-probe/routed_effects.erl",
                     22}]}.
    {func_info,{atom,routed_effects},{atom,pair},2}.
  {label,11}.
    {'%',{var_info,{x,0},[{type,{t_atom,any}}]}}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,0},{x,1}}.
    {move,{atom,first},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,5,0}.
    {put_list,{y,1},{y,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{y,1},{x,0}]}}.
    {deallocate,2}.
    return.


{function, other, 2, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2390/next-probe/routed_effects.erl",
                     23}]}.
    {func_info,{atom,routed_effects},{atom,other},2}.
  {label,13}.
    {'%',{var_info,{x,0},[{type,{t_atom,any}}]}}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{atom,second},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,5,0}.
    {put_list,{atom,other},{y,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    {deallocate,1}.
    return.


{function, update, 3, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2390/next-probe/routed_effects.erl",
                     24}]}.
    {func_info,{atom,routed_effects},{atom,update},3}.
  {label,15}.
    {'%',{var_info,{x,0},[{type,{t_atom,any}}]}}.
    {'%',{var_info,{x,1},[{type,{t_atom,[false,true]}}]}}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,2,0}.
    {put_list,{y,1},{y,0},{x,0}}.
    {deallocate,2}.
    return.


{function, all, 5, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2390/next-probe/routed_effects.erl",
                     25}]}.
    {func_info,{atom,routed_effects},{atom,all},5}.
  {label,17}.
    {'%',{var_info,{x,0},[{type,{t_atom,any}}]}}.
    {'%',{var_info,{x,1},[{type,pid}]}}.
    {allocate_heap,2,4,5}.
    {move,{x,4},{y,0}}.
    {move,{x,2},{y,1}}.
    {put_tuple2,{x,1},{list,[{x,1},{x,2},{x,3}]}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,2,0}.
    {put_list,{y,1},{y,0},{x,0}}.
    {deallocate,2}.
    return.


{function, note, 3, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2390/next-probe/routed_effects.erl",
                     26}]}.
    {func_info,{atom,routed_effects},{atom,note},3}.
  {label,19}.
    {test_heap,3,3}.
    {put_tuple2,{x,1},{list,[{x,1},{x,2}]}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, finish, 1, 21}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2390/next-probe/routed_effects.erl",
                     27}]}.
    {func_info,{atom,routed_effects},{atom,finish},1}.
  {label,21}.
    {call_ext_only,1,{extfunc,lists,reverse,1}}.


{function, module_info, 0, 23}.
  {label,22}.
    {line,[]}.
    {func_info,{atom,routed_effects},{atom,module_info},0}.
  {label,23}.
    {move,{atom,routed_effects},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 25}.
  {label,24}.
    {line,[]}.
    {func_info,{atom,routed_effects},{atom,module_info},1}.
  {label,25}.
    {move,{x,0},{x,1}}.
    {move,{atom,routed_effects},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
