{module, field_calls}.  %% version = 0

{exports, [{collect,1},
           {forward,1},
           {module_info,0},
           {module_info,1},
           {pair,1},
           {twice,1}]}.

{attributes, []}.

{labels, 17}.


{function, collect, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2342/field_calls.erl",3}]}.
    {func_info,{atom,field_calls},{atom,collect},1}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,0},4,{atom,data}]}.
    {allocate_heap,1,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {move,{x,0},{y,0}}.
    {make_fun3,{f,4},0,0,{x,0},{list,[]}}.
    {get_tuple_element,{y,0},3,{x,1}}.
    {call_ext,2,{extfunc,lists,flatmap,2}}.
    {get_tuple_element,{y,0},2,{x,1}}.
    {swap,{x,0},{x,1}}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {get_tuple_element,{y,0},1,{x,1}}.
    {swap,{x,0},{x,1}}.
    {trim,1,0}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {call_last,1,{f,6},0}. % finish/1


{function, unwrap, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2342/field_calls.erl",4}]}.
    {func_info,{atom,field_calls},{atom,unwrap},1}.
  {label,4}.
    {test,is_tagged_tuple,{f,3},[{x,0},2,{atom,item}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    return.


{function, finish, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2342/field_calls.erl",5}]}.
    {func_info,{atom,field_calls},{atom,finish},1}.
  {label,6}.
    {call_ext_only,1,{extfunc,lists,usort,1}}.


{function, pair, 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2342/field_calls.erl",6}]}.
    {func_info,{atom,field_calls},{atom,pair},1}.
  {label,8}.
    {test,is_tuple,{f,7},[{x,0}]}.
    {test,test_arity,{f,7},[{x,0},3]}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {call_ext,1,{extfunc,erlang,tuple_to_list,1}}.
    {test_heap,3,1}.
    {get_tuple_element,{y,0},2,{x,1}}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    {deallocate,1}.
    return.


{function, forward, 1, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2342/field_calls.erl",7}]}.
    {func_info,{atom,field_calls},{atom,forward},1}.
  {label,10}.
    {test,is_tuple,{f,9},[{x,0}]}.
    {test,test_arity,{f,9},[{x,0},3]}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{integer,1},{x,0}}.
    {call_ext,2,{extfunc,lists,duplicate,2}}.
    {test_heap,3,1}.
    {get_tuple_element,{y,0},2,{x,1}}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    {deallocate,1}.
    return.


{function, twice, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2342/field_calls.erl",8}]}.
    {func_info,{atom,field_calls},{atom,twice},1}.
  {label,12}.
    {test,is_tuple,{f,11},[{x,0}]}.
    {test,test_arity,{f,11},[{x,0},3]}.
    {allocate_heap,1,2,1}.
    {move,{x,0},{y,0}}.
    {put_list,{x,0},nil,{x,0}}.
    {call,1,{f,6}}. % finish/1
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test_heap,3,1}.
    {get_tuple_element,{y,0},2,{x,1}}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    {deallocate,1}.
    return.


{function, module_info, 0, 14}.
  {label,13}.
    {line,[]}.
    {func_info,{atom,field_calls},{atom,module_info},0}.
  {label,14}.
    {move,{atom,field_calls},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 16}.
  {label,15}.
    {line,[]}.
    {func_info,{atom,field_calls},{atom,module_info},1}.
  {label,16}.
    {move,{x,0},{x,1}}.
    {move,{atom,field_calls},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
