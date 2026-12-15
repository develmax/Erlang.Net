{module, late_fields}.  %% version = 0

{exports, [{close,2},
           {emit,1},
           {module_info,0},
           {module_info,1},
           {notify,2},
           {run,3},
           {setup,1},
           {shared,2},
           {start,1}]}.

{attributes, []}.

{labels, 27}.


{function, setup, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2348/late_fields.erl",4}]}.
    {func_info,{atom,late_fields},{atom,setup},1}.
  {label,2}.
    {test,is_tuple,{f,1},[{x,0}]}.
    {test,test_arity,{f,1},[{x,0},3]}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {get_tuple_element,{x,0},2,{x,1}}.
    {move,{atom,normal},{x,2}}.
    {move,{atom,mode},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2348/late_fields.erl",5}]}.
    {call_ext,3,{extfunc,proplists,get_value,3}}.
    {test_heap,5,1}.
    {get_tuple_element,{y,0},0,{x,1}}.
    {put_tuple2,{x,2},{list,[{atom,config},nil,{x,1},{x,0}]}}.
    {get_tuple_element,{y,0},1,{x,0}}.
    {swap,{x,0},{x,1}}.
    {call_last,3,{f,6},1}. % run/3


{function, start, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2348/late_fields.erl",6}]}.
    {func_info,{atom,late_fields},{atom,start},1}.
  {label,4}.
    {test,is_tuple,{f,3},[{x,0}]}.
    {test,test_arity,{f,3},[{x,0},3]}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {get_tuple_element,{x,0},2,{x,1}}.
    {move,{atom,normal},{x,2}}.
    {move,{atom,mode},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2348/late_fields.erl",7}]}.
    {call_ext,3,{extfunc,proplists,get_value,3}}.
    {test_heap,5,1}.
    {get_tuple_element,{y,0},0,{x,1}}.
    {put_tuple2,{x,2},{list,[{atom,config},nil,{x,1},{x,0}]}}.
    {get_tuple_element,{y,0},1,{x,0}}.
    {swap,{x,0},{x,1}}.
    {call_last,3,{f,6},1}. % run/3


{function, run, 3, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2348/late_fields.erl",8}]}.
    {func_info,{atom,late_fields},{atom,run},3}.
  {label,6}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    return.


{function, close, 2, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2348/late_fields.erl",9}]}.
    {func_info,{atom,late_fields},{atom,close},2}.
  {label,8}.
    {test,is_tagged_tuple,{f,7},[{x,1},4,{atom,info}]}.
    {allocate_heap,0,{alloc,[{words,0},{floats,0},{funs,1}]},2}.
    {make_fun3,{f,26},0,0,{x,0},{list,[]}}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2348/late_fields.erl",10}]}.
    {call_ext,2,{extfunc,lists,foreach,2}}.
    {move,{atom,done},{x,0}}.
    {deallocate,0}.
    return.


{function, notify, 2, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2348/late_fields.erl",12}]}.
    {func_info,{atom,late_fields},{atom,notify},2}.
  {label,10}.
    {test,is_tagged_tuple,{f,9},[{x,1},4,{atom,info}]}.
    {allocate_heap,0,{alloc,[{words,1},{floats,0},{funs,1}]},2}.
    {make_fun3,{f,24},0,0,{x,0},{list,[{x,0}]}}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2348/late_fields.erl",13}]}.
    {call_ext,2,{extfunc,lists,foreach,2}}.
    {move,{atom,done},{x,0}}.
    {deallocate,0}.
    return.


{function, emit, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2348/late_fields.erl",15}]}.
    {func_info,{atom,late_fields},{atom,emit},1}.
  {label,12}.
    {test,is_tagged_tuple,{f,11},[{x,0},4,{atom,info}]}.
    {allocate_heap,0,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,22},0,0,{x,1},{list,[]}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {swap,{x,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2348/late_fields.erl",16}]}.
    {call_ext,2,{extfunc,lists,foreach,2}}.
    {move,{atom,done},{x,0}}.
    {deallocate,0}.
    return.


{function, shared, 2, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2348/late_fields.erl",18}]}.
    {func_info,{atom,late_fields},{atom,shared},2}.
  {label,14}.
    {test,is_tagged_tuple,{f,13},[{x,1},4,{atom,info}]}.
    {allocate_heap,0,{alloc,[{words,1},{floats,0},{funs,1}]},2}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {make_fun3,{f,20},0,0,{x,0},{list,[{x,1}]}}.
    {line,[{location,"artifacts/beam-local/part-2348/late_fields.erl",19}]}.
    {call_ext,2,{extfunc,lists,foreach,2}}.
    {move,{atom,done},{x,0}}.
    {deallocate,0}.
    return.


{function, module_info, 0, 16}.
  {label,15}.
    {line,[]}.
    {func_info,{atom,late_fields},{atom,module_info},0}.
  {label,16}.
    {move,{atom,late_fields},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 18}.
  {label,17}.
    {line,[]}.
    {func_info,{atom,late_fields},{atom,module_info},1}.
  {label,18}.
    {move,{x,0},{x,1}}.
    {move,{atom,late_fields},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-shared/2-fun-0-', 2, 20}.
  {label,19}.
    {line,[{location,"artifacts/beam-local/part-2348/late_fields.erl",19}]}.
    {func_info,{atom,late_fields},{atom,'-shared/2-fun-0-'},2}.
  {label,20}.
    {allocate_heap,0,4,2}.
    {bif,self,{f,0},[],{x,2}}.
    {put_tuple2,{x,1},{list,[{atom,same},{x,0},{x,1}]}}.
    {move,{x,2},{x,0}}.
    send.
    {deallocate,0}.
    return.


{function, '-emit/1-fun-0-', 1, 22}.
  {label,21}.
    {line,[{location,"artifacts/beam-local/part-2348/late_fields.erl",16}]}.
    {func_info,{atom,late_fields},{atom,'-emit/1-fun-0-'},1}.
  {label,22}.
    {allocate_heap,0,3,1}.
    {bif,self,{f,0},[],{x,1}}.
    {put_tuple2,{x,0},{list,[{atom,got},{x,0}]}}.
    {swap,{x,0},{x,1}}.
    send.
    {deallocate,0}.
    return.


{function, '-notify/2-fun-0-', 2, 24}.
  {label,23}.
    {line,[{location,"artifacts/beam-local/part-2348/late_fields.erl",13}]}.
    {func_info,{atom,late_fields},{atom,'-notify/2-fun-0-'},2}.
  {label,24}.
    {allocate_heap,0,3,2}.
    {put_tuple2,{x,0},{list,[{atom,sent},{x,0}]}}.
    {swap,{x,0},{x,1}}.
    send.
    {deallocate,0}.
    return.


{function, '-close/2-fun-0-', 1, 26}.
  {label,25}.
    {line,[{location,"artifacts/beam-local/part-2348/late_fields.erl",10}]}.
    {func_info,{atom,late_fields},{atom,'-close/2-fun-0-'},1}.
  {label,26}.
    {allocate_heap,0,3,1}.
    {bif,self,{f,0},[],{x,1}}.
    {put_tuple2,{x,0},{list,[{atom,seen},{x,0}]}}.
    {swap,{x,0},{x,1}}.
    send.
    {deallocate,0}.
    return.
