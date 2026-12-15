{module, map_watch}.  %% version = 0

{exports, [{late,1},{module_info,0},{module_info,1},{start,1},{stop,1}]}.

{attributes, []}.

{labels, 33}.


{function, start, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2374/next-probe/map_watch.erl",
                     3}]}.
    {func_info,{atom,map_watch},{atom,start},1}.
  {label,2}.
    {test,is_map,{f,1},[{x,0}]}.
    {get_map_elements,{f,1},
                      {tr,{x,0},{t_map,any,any}},
                      {list,[{atom,mode},{x,1}]}}.
    {test,is_eq_exact,{f,1},[{x,1},{atom,auto}]}.
    {allocate,3,1}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,0},{y,2}}.
    {bif,self,{f,0},[],{y,1}}.
    {move,{atom,watcher_fixture},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2374/next-probe/map_watch.erl",
                     5}]}.
    {call_ext,1,{extfunc,erlang,whereis,1}}.
    {test,is_eq_exact,{f,8},[{x,0},{atom,undefined}]}.
    {test_heap,{alloc,[{words,1},{floats,0},{funs,1}]},0}.
    {make_fun3,{f,32},0,0,{x,0},{list,[{y,1}]}}.
    {'%',{var_info,{x,0},[{fun_type,{t_atom,[ok]}}]}}.
    {move,{literal,[monitor]},{x,1}}.
    {init_yregs,{list,[{y,1}]}}.
    {line,[{location,"artifacts/beam-local/part-2374/next-probe/map_watch.erl",
                     7}]}.
    {call_ext,2,{extfunc,erlang,spawn_opt,2}}.
    {test,is_tuple,{f,9},[{x,0}]}.
    {test,test_arity,{f,9},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{y,1}}.
    {get_tuple_element,{x,0},1,{y,0}}.
  {label,3}.
    {loop_rec,{f,7},{x,0}}.
    {test,is_tuple,{f,6},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,6},
                        {list,[2,{f,5},5,{f,4}]}}.
  {label,4}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {get_tuple_element,{x,0},2,{x,3}}.
    {get_tuple_element,{x,0},3,{x,4}}.
    {test,is_eq_exact,{f,6},[{x,1},{atom,'DOWN'}]}.
    {test,is_eq_exact,{f,6},[{x,3},{atom,process}]}.
    {test,is_eq_exact,{f,6},[{x,2},{y,0}]}.
    {test,is_eq_exact,{f,6},[{x,4},{y,1}]}.
    {test_heap,3,1}.
    {get_tuple_element,{x,0},4,{x,0}}.
    remove_message.
    {put_tuple2,{x,0},{list,[{atom,failed},{x,0}]}}.
    {deallocate,3}.
    return.
  {label,5}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_eq_exact,{f,6},[{x,0},{atom,online}]}.
    {test,is_eq_exact,{f,6},[{x,1},{y,1}]}.
    remove_message.
    {move,{y,0},{x,0}}.
    {trim,2,1}.
    {line,[{location,"artifacts/beam-local/part-2374/next-probe/map_watch.erl",
                     11}]}.
    {call_ext,1,{extfunc,erlang,demonitor,1}}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{atom,ready},{y,0}]}}.
    {deallocate,1}.
    return.
  {label,6}.
    {loop_rec_end,{f,3}}.
  {label,7}.
    {wait,{f,3}}.
  {label,8}.
    {move,{literal,{error,busy}},{x,0}}.
    {deallocate,3}.
    return.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2374/next-probe/map_watch.erl",
                     7}]}.
    {badmatch,{x,0}}.


{function, stop, 1, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2374/next-probe/map_watch.erl",
                     16}]}.
    {func_info,{atom,map_watch},{atom,stop},1}.
  {label,11}.
    {test,is_map,{f,10},[{x,0}]}.
    {get_map_elements,{f,10},
                      {tr,{x,0},{t_map,any,any}},
                      {list,[{atom,mode},{x,1}]}}.
    {test,is_eq_exact,{f,10},[{x,1},{atom,auto}]}.
    {allocate,2,0}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{atom,watcher_fixture},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2374/next-probe/map_watch.erl",
                     17}]}.
    {call_ext,1,{extfunc,erlang,whereis,1}}.
    {move,{x,0},{y,1}}.
    {test,is_eq_exact,{f,12},[{x,0},{atom,undefined}]}.
    {move,{atom,idle},{x,0}}.
    {deallocate,2}.
    return.
  {label,12}.
    {recv_marker_reserve,{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{atom,process},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2374/next-probe/map_watch.erl",
                     20}]}.
    {call_ext,2,{extfunc,erlang,monitor,2}}.
    {recv_marker_bind,{y,0},{x,0}}.
    {move,{x,0},{y,0}}.
    {move,{y,1},{x,0}}.
    {move,{atom,finish},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2374/next-probe/map_watch.erl",
                     21}]}.
    send.
    {recv_marker_use,{y,0}}.
  {label,13}.
    {loop_rec,{f,15},{x,0}}.
    {test,is_tagged_tuple,{f,14},[{x,0},5,{atom,'DOWN'}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {get_tuple_element,{x,0},2,{x,2}}.
    {get_tuple_element,{x,0},3,{x,0}}.
    {test,is_eq_exact,{f,14},[{x,2},{atom,process}]}.
    {test,is_eq_exact,{f,14},[{x,1},{tr,{y,0},reference}]}.
    {test,is_eq_exact,{f,14},[{x,0},{y,1}]}.
    {recv_marker_clear,{y,0}}.
    remove_message.
    {move,{atom,stopped},{x,0}}.
    {deallocate,2}.
    return.
  {label,14}.
    {loop_rec_end,{f,13}}.
  {label,15}.
    {wait,{f,13}}.


{function, late, 1, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2374/next-probe/map_watch.erl",
                     24}]}.
    {func_info,{atom,map_watch},{atom,late},1}.
  {label,17}.
    {test,is_map,{f,16},[{x,0}]}.
    {get_map_elements,{f,16},
                      {tr,{x,0},{t_map,any,any}},
                      {list,[{atom,mode},{x,1}]}}.
    {test,is_eq_exact,{f,16},[{x,1},{atom,auto}]}.
    {allocate,2,0}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{atom,watcher_fixture},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2374/next-probe/map_watch.erl",
                     25}]}.
    {call_ext,1,{extfunc,erlang,whereis,1}}.
    {move,{x,0},{y,1}}.
    {test,is_eq_exact,{f,18},[{x,0},{atom,undefined}]}.
    {move,{atom,idle},{x,0}}.
    {deallocate,2}.
    return.
  {label,18}.
    {recv_marker_reserve,{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{atom,process},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2374/next-probe/map_watch.erl",
                     28}]}.
    {call_ext,2,{extfunc,erlang,monitor,2}}.
    {recv_marker_bind,{y,0},{x,0}}.
    {move,{x,0},{y,0}}.
    {move,{y,1},{x,0}}.
    {move,{atom,finish},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2374/next-probe/map_watch.erl",
                     29}]}.
    send.
    {recv_marker_use,{y,0}}.
  {label,19}.
    {loop_rec,{f,21},{x,0}}.
    {test,is_tagged_tuple,{f,20},[{x,0},5,{atom,'DOWN'}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {get_tuple_element,{x,0},2,{x,2}}.
    {get_tuple_element,{x,0},3,{x,0}}.
    {test,is_eq_exact,{f,20},[{x,2},{atom,process}]}.
    {test,is_eq_exact,{f,20},[{x,1},{tr,{y,0},reference}]}.
    {test,is_eq_exact,{f,20},[{x,0},{y,1}]}.
    {recv_marker_clear,{y,0}}.
    remove_message.
    {move,{atom,stopped},{x,0}}.
    {deallocate,2}.
    return.
  {label,20}.
    {loop_rec_end,{f,19}}.
  {label,21}.
    timeout.
    {recv_marker_clear,{y,0}}.
    {move,{atom,late},{x,0}}.
    {deallocate,2}.
    return.


{function, init, 1, 23}.
  {label,22}.
    {line,[{location,"artifacts/beam-local/part-2374/next-probe/map_watch.erl",
                     32}]}.
    {func_info,{atom,map_watch},{atom,init},1}.
  {label,23}.
    {'%',{var_info,{x,0},[{type,pid}]}}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {bif,self,{f,0},[],{x,1}}.
    {move,{atom,watcher_fixture},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2374/next-probe/map_watch.erl",
                     33}]}.
    {call_ext,2,{extfunc,erlang,register,2}}.
    {test_heap,3,0}.
    {bif,self,{f,0},[],{x,0}}.
    {put_tuple2,{x,1},{list,[{x,0},{atom,online}]}}.
    {move,{y,0},{x,0}}.
    {init_yregs,{list,[{y,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2374/next-probe/map_watch.erl",
                     34}]}.
    send.
  {label,24}.
    {loop_rec,{f,26},{x,0}}.
    {test,is_eq_exact,{f,25},[{x,0},{atom,finish}]}.
    remove_message.
    {move,{atom,ok},{x,0}}.
    {deallocate,1}.
    return.
  {label,25}.
    {loop_rec_end,{f,24}}.
  {label,26}.
    {wait,{f,24}}.


{function, module_info, 0, 28}.
  {label,27}.
    {line,[]}.
    {func_info,{atom,map_watch},{atom,module_info},0}.
  {label,28}.
    {move,{atom,map_watch},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 30}.
  {label,29}.
    {line,[]}.
    {func_info,{atom,map_watch},{atom,module_info},1}.
  {label,30}.
    {move,{x,0},{x,1}}.
    {move,{atom,map_watch},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-start/1-fun-0-', 1, 32}.
  {label,31}.
    {line,[{location,"artifacts/beam-local/part-2374/next-probe/map_watch.erl",
                     7}]}.
    {func_info,{atom,map_watch},{atom,'-start/1-fun-0-'},1}.
  {label,32}.
    {'%',{var_info,{x,0},[{type,pid}]}}.
    {call_only,1,{f,23}}. % init/1
