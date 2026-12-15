{module, field_inputs}.  %% version = 0

{exports, [{go,2},{module_info,0},{module_info,1}]}.

{attributes, []}.

{labels, 16}.


{function, go, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2344/field_inputs.erl",3}]}.
    {func_info,{atom,field_inputs},{atom,go},2}.
  {label,2}.
    {test,is_tuple,{f,1},[{x,1}]}.
    {test,test_arity,{f,1},[{x,1},3]}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {get_tuple_element,{x,1},2,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2344/field_inputs.erl",4}]}.
    {call,1,{f,12}}. % '-go/2-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,nil}]}}.
    {get_tuple_element,{y,0},0,{x,0}}.
    {move,{y,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2344/field_inputs.erl",5}]}.
    {call,2,{f,4}}. % pass/2
    {get_tuple_element,{y,0},1,{x,0}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2344/field_inputs.erl",6}]}.
    {call,1,{f,6}}. % consume/1
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2344/field_inputs.erl",7}]}.
    {call_ext_last,1,{extfunc,erlang,exit,1},1}.


{function, pass, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2344/field_inputs.erl",8}]}.
    {func_info,{atom,field_inputs},{atom,pass},2}.
  {label,4}.
    {'%',{var_info,{x,1},[{type,{t_tuple,3,true,#{}}}]}}.
    {test_heap,3,2}.
    {put_tuple2,{x,1},{list,[{x,0},{x,1}]}}.
    {move,{atom,first},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, consume, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2344/field_inputs.erl",9}]}.
    {func_info,{atom,field_inputs},{atom,consume},1}.
  {label,6}.
    {move,{x,0},{x,1}}.
    {move,{atom,second},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, module_info, 0, 8}.
  {label,7}.
    {line,[]}.
    {func_info,{atom,field_inputs},{atom,module_info},0}.
  {label,8}.
    {move,{atom,field_inputs},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,field_inputs},{atom,module_info},1}.
  {label,10}.
    {move,{x,0},{x,1}}.
    {move,{atom,field_inputs},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-go/2-lc$^0/1-0-', 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2344/field_inputs.erl",4}]}.
    {func_info,{atom,field_inputs},{atom,'-go/2-lc$^0/1-0-'},1}.
  {label,12}.
    {test,is_nonempty_list,{f,14},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tuple,{f,13},[{x,1}]}.
    {test,test_arity,{f,13},[{x,1},2]}.
    {allocate_heap,1,3,2}.
    {move,{x,0},{y,0}}.
    {get_tuple_element,{x,1},0,{x,0}}.
    {put_tuple2,{x,0},{list,[{x,0},{atom,done}]}}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {swap,{x,0},{x,1}}.
    send.
    {move,{y,0},{x,0}}.
    {call_last,1,{f,12},1}. % '-go/2-lc$^0/1-0-'/1
  {label,13}.
    {call_only,1,{f,12}}. % '-go/2-lc$^0/1-0-'/1
  {label,14}.
    {test,is_nil,{f,15},[{x,0}]}.
    return.
  {label,15}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
