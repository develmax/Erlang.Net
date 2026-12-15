{module, alias_fields}.  %% version = 0

{exports, [{isolated,1},
           {keep,1},
           {module_info,0},
           {module_info,1},
           {pack,1},
           {unpack,1}]}.

{attributes, []}.

{labels, 19}.


{function, pack, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2349/alias_fields.erl",3}]}.
    {func_info,{atom,alias_fields},{atom,pack},1}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,0},3,{atom,entry}]}.
    {allocate,2,1}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,0},{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2349/alias_fields.erl",4}]}.
    {call,1,{f,10}}. % first/1
    {'%',{var_info,{x,0},[{type,{t_integer,{0,134217727}}}]}}.
    {move,{x,0},{y,0}}.
    {move,{y,1},{x,0}}.
    {call,1,{f,12}}. % second/1
    {'%',{var_info,{x,0},[{type,{t_bitstring,8,false}}]}}.
    {test_heap,6,1}.
    {get_tuple_element,{y,1},2,{x,1}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {call_last,1,{f,14},2}. % collect/1


{function, keep, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2349/alias_fields.erl",5}]}.
    {func_info,{atom,alias_fields},{atom,keep},1}.
  {label,4}.
    {test,is_tagged_tuple,{f,3},[{x,0},3,{atom,entry}]}.
    {allocate,2,1}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,0},{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2349/alias_fields.erl",6}]}.
    {call,1,{f,10}}. % first/1
    {'%',{var_info,{x,0},[{type,{t_integer,{0,134217727}}}]}}.
    {move,{x,0},{y,0}}.
    {move,{y,1},{x,0}}.
    {call,1,{f,12}}. % second/1
    {'%',{var_info,{x,0},[{type,{t_bitstring,8,false}}]}}.
    {test_heap,4,1}.
    {get_tuple_element,{y,1},2,{x,1}}.
    {put_tuple2,{x,0},{list,[{x,1},{y,0},{x,0}]}}.
    {deallocate,2}.
    return.


{function, isolated, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2349/alias_fields.erl",7}]}.
    {func_info,{atom,alias_fields},{atom,isolated},1}.
  {label,6}.
    {test,is_tagged_tuple,{f,5},[{x,0},3,{atom,entry}]}.
    {allocate,2,1}.
    {get_tuple_element,{x,0},1,{y,1}}.
    {get_tuple_element,{x,0},2,{y,0}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2349/alias_fields.erl",8}]}.
    {call,1,{f,10}}. % first/1
    {'%',{var_info,{x,0},[{type,{t_integer,{0,134217727}}}]}}.
    {swap,{y,1},{x,0}}.
    {call,1,{f,12}}. % second/1
    {'%',{var_info,{x,0},[{type,{t_bitstring,8,false}}]}}.
    {test_heap,4,1}.
    {put_tuple2,{x,0},{list,[{y,0},{y,1},{x,0}]}}.
    {deallocate,2}.
    return.


{function, unpack, 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2349/alias_fields.erl",9}]}.
    {func_info,{atom,alias_fields},{atom,unpack},1}.
  {label,8}.
    {test,is_tagged_tuple,{f,7},[{x,0},3,{atom,entry}]}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2349/alias_fields.erl",10}]}.
    {call,1,{f,10}}. % first/1
    {'%',{var_info,{x,0},[{type,{t_integer,{0,134217727}}}]}}.
    {test_heap,3,1}.
    {get_tuple_element,{y,0},2,{x,1}}.
    {put_tuple2,{x,0},{list,[{x,1},{x,0}]}}.
    {deallocate,1}.
    return.


{function, first, 1, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2349/alias_fields.erl",11}]}.
    {func_info,{atom,alias_fields},{atom,first},1}.
  {label,10}.
    {call_ext_only,1,{extfunc,erlang,phash2,1}}.


{function, second, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2349/alias_fields.erl",12}]}.
    {func_info,{atom,alias_fields},{atom,second},1}.
  {label,12}.
    {call_ext_only,1,{extfunc,erlang,term_to_binary,1}}.


{function, collect, 1, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2349/alias_fields.erl",13}]}.
    {func_info,{atom,alias_fields},{atom,collect},1}.
  {label,14}.
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {call_ext_only,1,{extfunc,erlang,list_to_tuple,1}}.


{function, module_info, 0, 16}.
  {label,15}.
    {line,[]}.
    {func_info,{atom,alias_fields},{atom,module_info},0}.
  {label,16}.
    {move,{atom,alias_fields},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 18}.
  {label,17}.
    {line,[]}.
    {func_info,{atom,alias_fields},{atom,module_info},1}.
  {label,18}.
    {move,{x,0},{x,1}}.
    {move,{atom,alias_fields},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
