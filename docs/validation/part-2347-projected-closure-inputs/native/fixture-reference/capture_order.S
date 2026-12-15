{module, capture_order}.  %% version = 0

{exports, [{check,4},
           {merge,3},
           {module_info,0},
           {module_info,1},
           {reverse,3},
           {unknown,4}]}.

{attributes, []}.

{labels, 33}.


{function, merge, 3, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2347/capture_order.erl",3}]}.
    {func_info,{atom,capture_order},{atom,merge},3}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,2},2,{atom,row}]}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2347/capture_order.erl",4}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {swap,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2347/capture_order.erl",5}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {test_heap,{alloc,[{words,2},{floats,0},{funs,1}]},1}.
    {get_tuple_element,{y,0},1,{x,1}}.
    {make_fun3,{f,32},0,0,{x,0},{list,[{x,1},{x,0}]}}.
    {'%',{var_info,{x,0},[{fun_type,{t_cons,any,any}}]}}.
    {move,{y,1},{x,2}}.
    {move,nil,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2347/capture_order.erl",6}]}.
    {call_ext_last,3,{extfunc,lists,foldl,3},2}.


{function, reverse, 3, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2347/capture_order.erl",7}]}.
    {func_info,{atom,capture_order},{atom,reverse},3}.
  {label,4}.
    {test,is_tagged_tuple,{f,3},[{x,2},2,{atom,row}]}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2347/capture_order.erl",8}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {swap,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2347/capture_order.erl",9}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {test_heap,{alloc,[{words,2},{floats,0},{funs,1}]},1}.
    {get_tuple_element,{y,0},1,{x,1}}.
    {make_fun3,{f,30},0,0,{x,0},{list,[{x,1},{x,0}]}}.
    {'%',{var_info,{x,0},[{fun_type,{t_cons,any,any}}]}}.
    {move,{y,1},{x,2}}.
    {move,nil,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2347/capture_order.erl",10}]}.
    {call_ext_last,3,{extfunc,lists,foldl,3},2}.


{function, add, 4, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2347/capture_order.erl",11}]}.
    {func_info,{atom,capture_order},{atom,add},4}.
  {label,6}.
    {'%',{var_info,{x,2},[{type,{t_list,any,nil}}]}}.
    {test_heap,6,4}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    {put_list,{x,0},{x,3},{x,0}}.
    return.


{function, check, 4, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2347/capture_order.erl",12}]}.
    {func_info,{atom,capture_order},{atom,check},4}.
  {label,8}.
    {allocate,3,4}.
    {move,{x,3},{y,0}}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {select_val,{x,0},{f,12},{list,[{atom,false},{f,9},{atom,true},{f,11}]}}.
  {label,9}.
    {test,is_eq,{f,10},[{x,1},{x,2}]}.
    {move,{atom,true},{x,0}}.
    {jump,{f,11}}.
  {label,10}.
    {move,{x,1},{x,0}}.
    {move,{x,3},{x,1}}.
    {call_ext,2,{extfunc,lists,member,2}}.
  {label,11}.
    {move,{y,0},{x,3}}.
    {move,{y,1},{x,2}}.
    {move,{y,2},{x,1}}.
    {call_last,4,{f,14},3}. % push/4
  {label,12}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,badarg},{x,0}]}}.
    {call_ext_last,1,{extfunc,erlang,error,1},3}.


{function, push, 4, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2347/capture_order.erl",13}]}.
    {func_info,{atom,capture_order},{atom,push},4}.
  {label,14}.
    {'%',{var_info,{x,0},[{type,{t_atom,[false,true]}}]}}.
    {test,is_eq_exact,{f,15},[{x,0},{atom,true}]}.
    {test_heap,5,4}.
    {put_tuple2,{x,0},{list,[{x,1},{x,2}]}}.
    {put_list,{x,0},{x,3},{x,0}}.
    return.
  {label,15}.
    {move,{x,3},{x,0}}.
    return.


{function, unknown, 4, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2347/capture_order.erl",15}]}.
    {func_info,{atom,capture_order},{atom,unknown},4}.
  {label,17}.
    {select_val,{x,0},{f,20},{list,[{atom,false},{f,19},{atom,true},{f,18}]}}.
  {label,18}.
    {move,{x,2},{x,0}}.
  {label,19}.
    {call_only,4,{f,22}}. % open/4
  {label,20}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,badarg},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, open, 4, 22}.
  {label,21}.
    {line,[{location,"artifacts/beam-local/part-2347/capture_order.erl",16}]}.
    {func_info,{atom,capture_order},{atom,open},4}.
  {label,22}.
    {select_val,{x,0},{f,21},{list,[{atom,false},{f,24},{atom,true},{f,23}]}}.
  {label,23}.
    {test_heap,5,4}.
    {put_tuple2,{x,0},{list,[{x,1},{x,2}]}}.
    {put_list,{x,0},{x,3},{x,0}}.
    return.
  {label,24}.
    {move,{x,3},{x,0}}.
    return.


{function, module_info, 0, 26}.
  {label,25}.
    {line,[]}.
    {func_info,{atom,capture_order},{atom,module_info},0}.
  {label,26}.
    {move,{atom,capture_order},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 28}.
  {label,27}.
    {line,[]}.
    {func_info,{atom,capture_order},{atom,module_info},1}.
  {label,28}.
    {move,{x,0},{x,1}}.
    {move,{atom,capture_order},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-reverse/3-fun-0-', 4, 30}.
  {label,29}.
    {line,[{location,"artifacts/beam-local/part-2347/capture_order.erl",10}]}.
    {func_info,{atom,capture_order},{atom,'-reverse/3-fun-0-'},4}.
  {label,30}.
    {'%',{var_info,{x,3},[{type,{t_list,any,nil}}]}}.
    {swap,{x,3},{x,2}}.
    {swap,{x,1},{x,3}}.
    {call_only,4,{f,6}}. % add/4


{function, '-merge/3-fun-0-', 4, 32}.
  {label,31}.
    {line,[{location,"artifacts/beam-local/part-2347/capture_order.erl",6}]}.
    {func_info,{atom,capture_order},{atom,'-merge/3-fun-0-'},4}.
  {label,32}.
    {'%',{var_info,{x,3},[{type,{t_list,any,nil}}]}}.
    {swap,{x,3},{x,2}}.
    {swap,{x,1},{x,3}}.
    {call_only,4,{f,6}}. % add/4
