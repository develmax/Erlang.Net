{module, first_use}.  %% version = 0

{exports, [{early,1},
           {finish,3},
           {module_info,0},
           {module_info,1},
           {sequence,1},
           {unpack,1}]}.

{attributes, []}.

{labels, 17}.


{function, finish, 3, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2350/first_use.erl",3}]}.
    {func_info,{atom,first_use},{atom,finish},3}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,0},5,{atom,info}]}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2350/first_use.erl",4}]}.
    {call,1,{f,4}}. % reverse/1
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {get_tuple_element,{y,1},4,{x,1}}.
    {swap,{x,0},{x,1}}.
    {init_yregs,{list,[{y,1}]}}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{y,0},{x,0}]}}.
    {deallocate,2}.
    return.


{function, reverse, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2350/first_use.erl",5}]}.
    {func_info,{atom,first_use},{atom,reverse},1}.
  {label,4}.
    {call_ext_only,1,{extfunc,lists,reverse,1}}.


{function, unpack, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2350/first_use.erl",6}]}.
    {func_info,{atom,first_use},{atom,unpack},1}.
  {label,6}.
    {test,is_tagged_tuple,{f,5},[{x,0},3,{atom,entry}]}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2350/first_use.erl",7}]}.
    {call,1,{f,12}}. % first/1
    {'%',{var_info,{x,0},[{type,{t_integer,{0,134217727}}}]}}.
    {test_heap,3,1}.
    {get_tuple_element,{y,0},2,{x,1}}.
    {put_tuple2,{x,0},{list,[{x,1},{x,0}]}}.
    {deallocate,1}.
    return.


{function, early, 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2350/first_use.erl",8}]}.
    {func_info,{atom,first_use},{atom,early},1}.
  {label,8}.
    {test,is_tagged_tuple,{f,7},[{x,0},3,{atom,entry}]}.
    {allocate,1,1}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {get_tuple_element,{x,0},2,{y,0}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2350/first_use.erl",9}]}.
    {call,1,{f,12}}. % first/1
    {'%',{var_info,{x,0},[{type,{t_integer,{0,134217727}}}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{y,0},{x,0}]}}.
    {deallocate,1}.
    return.


{function, sequence, 1, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2350/first_use.erl",10}]}.
    {func_info,{atom,first_use},{atom,sequence},1}.
  {label,10}.
    {test,is_tagged_tuple,{f,9},[{x,0},3,{atom,entry}]}.
    {allocate,2,1}.
    {init_yregs,{list,[{y,0}]}}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {get_tuple_element,{x,0},2,{y,1}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2350/first_use.erl",11}]}.
    {call,1,{f,12}}. % first/1
    {'%',{var_info,{x,0},[{type,{t_integer,{0,134217727}}}]}}.
    {move,{x,0},{y,0}}.
    {move,{y,1},{x,0}}.
    {call,1,{f,12}}. % first/1
    {'%',{var_info,{x,0},[{type,{t_integer,{0,134217727}}}]}}.
    {test_heap,4,1}.
    {put_tuple2,{x,0},{list,[{y,1},{y,0},{x,0}]}}.
    {deallocate,2}.
    return.


{function, first, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2350/first_use.erl",12}]}.
    {func_info,{atom,first_use},{atom,first},1}.
  {label,12}.
    {call_ext_only,1,{extfunc,erlang,phash2,1}}.


{function, module_info, 0, 14}.
  {label,13}.
    {line,[]}.
    {func_info,{atom,first_use},{atom,module_info},0}.
  {label,14}.
    {move,{atom,first_use},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 16}.
  {label,15}.
    {line,[]}.
    {func_info,{atom,first_use},{atom,module_info},1}.
  {label,16}.
    {move,{x,0},{x,1}}.
    {move,{atom,first_use},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
