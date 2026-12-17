{module, send_rows}.  %% version = 0

{exports, [{collect,1},
           {dispatch,1},
           {module_info,0},
           {module_info,1},
           {notify,1}]}.

{attributes, []}.

{labels, 26}.


{function, dispatch, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2343/send_rows.erl",3}]}.
    {func_info,{atom,send_rows},{atom,dispatch},1}.
  {label,2}.
    {allocate,0,1}.
    {call,1,{f,22}}. % '-dispatch/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,nil}]}}.
    {move,{atom,ok},{x,0}}.
    {deallocate,0}.
    return.


{function, collect, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2343/send_rows.erl",4}]}.
    {func_info,{atom,send_rows},{atom,collect},1}.
  {label,4}.
    {call_only,1,{f,17}}. % '-collect/1-lc$^0/1-0-'/1


{function, notify, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2343/send_rows.erl",5}]}.
    {func_info,{atom,send_rows},{atom,notify},1}.
  {label,6}.
    {allocate,0,1}.
    {call,1,{f,12}}. % '-notify/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,nil}]}}.
    {move,{atom,done},{x,0}}.
    {deallocate,0}.
    return.


{function, module_info, 0, 8}.
  {label,7}.
    {line,[]}.
    {func_info,{atom,send_rows},{atom,module_info},0}.
  {label,8}.
    {move,{atom,send_rows},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,send_rows},{atom,module_info},1}.
  {label,10}.
    {move,{x,0},{x,1}}.
    {move,{atom,send_rows},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-notify/1-lc$^0/1-0-', 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2343/send_rows.erl",5}]}.
    {func_info,{atom,send_rows},{atom,'-notify/1-lc$^0/1-0-'},1}.
  {label,12}.
    {test,is_nonempty_list,{f,14},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tuple,{f,13},[{x,1}]}.
    {test,test_arity,{f,13},[{x,1},2]}.
    {allocate_heap,1,3,2}.
    {move,{x,0},{y,0}}.
    {get_tuple_element,{x,1},0,{x,0}}.
    {put_tuple2,{x,0},{list,[{x,0},{atom,ready}]}}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {swap,{x,0},{x,1}}.
    send.
    {move,{y,0},{x,0}}.
    {call_last,1,{f,12},1}. % '-notify/1-lc$^0/1-0-'/1
  {label,13}.
    {call_only,1,{f,12}}. % '-notify/1-lc$^0/1-0-'/1
  {label,14}.
    {test,is_nil,{f,15},[{x,0}]}.
    return.
  {label,15}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-collect/1-lc$^0/1-0-', 1, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2343/send_rows.erl",4}]}.
    {func_info,{atom,send_rows},{atom,'-collect/1-lc$^0/1-0-'},1}.
  {label,17}.
    {test,is_nonempty_list,{f,19},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tuple,{f,18},[{x,1}]}.
    {test,test_arity,{f,18},[{x,1},3]}.
    {allocate_heap,1,3,2}.
    {move,{x,0},{y,0}}.
    {get_tuple_element,{x,1},1,{x,0}}.
    {put_tuple2,{x,0},{list,[{x,0},{atom,done}]}}.
    {get_tuple_element,{x,1},2,{x,1}}.
    {swap,{x,0},{x,1}}.
    send.
    {swap,{y,0},{x,0}}.
    {call,1,{f,17}}. % '-collect/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,18}.
    {call_only,1,{f,17}}. % '-collect/1-lc$^0/1-0-'/1
  {label,19}.
    {test,is_nil,{f,20},[{x,0}]}.
    return.
  {label,20}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-dispatch/1-lc$^0/1-0-', 1, 22}.
  {label,21}.
    {line,[{location,"artifacts/beam-local/part-2343/send_rows.erl",3}]}.
    {func_info,{atom,send_rows},{atom,'-dispatch/1-lc$^0/1-0-'},1}.
  {label,22}.
    {test,is_nonempty_list,{f,24},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tuple,{f,23},[{x,1}]}.
    {test,test_arity,{f,23},[{x,1},3]}.
    {allocate_heap,1,3,2}.
    {move,{x,0},{y,0}}.
    {get_tuple_element,{x,1},1,{x,0}}.
    {put_tuple2,{x,0},{list,[{x,0},{atom,done}]}}.
    {get_tuple_element,{x,1},2,{x,1}}.
    {swap,{x,0},{x,1}}.
    send.
    {move,{y,0},{x,0}}.
    {call_last,1,{f,22},1}. % '-dispatch/1-lc$^0/1-0-'/1
  {label,23}.
    {call_only,1,{f,22}}. % '-dispatch/1-lc$^0/1-0-'/1
  {label,24}.
    {test,is_nil,{f,25},[{x,0}]}.
    return.
  {label,25}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
