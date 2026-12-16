{module, tuple_mapper}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{reverse,1},{run,1}]}.

{attributes, []}.

{labels, 19}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2413/next-probe/tuple_mapper.erl",
                     3}]}.
    {func_info,{atom,tuple_mapper},{atom,run},1}.
  {label,2}.
    {call_only,1,{f,15}}. % '-run/1-lc$^0/1-0-'/1


{function, reverse, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2413/next-probe/tuple_mapper.erl",
                     4}]}.
    {func_info,{atom,tuple_mapper},{atom,reverse},1}.
  {label,4}.
    {call_only,1,{f,10}}. % '-reverse/1-lc$^0/1-0-'/1


{function, module_info, 0, 6}.
  {label,5}.
    {line,[]}.
    {func_info,{atom,tuple_mapper},{atom,module_info},0}.
  {label,6}.
    {move,{atom,tuple_mapper},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 8}.
  {label,7}.
    {line,[]}.
    {func_info,{atom,tuple_mapper},{atom,module_info},1}.
  {label,8}.
    {move,{x,0},{x,1}}.
    {move,{atom,tuple_mapper},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-reverse/1-lc$^0/1-0-', 1, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2413/next-probe/tuple_mapper.erl",
                     4}]}.
    {func_info,{atom,tuple_mapper},{atom,'-reverse/1-lc$^0/1-0-'},1}.
  {label,10}.
    {test,is_nonempty_list,{f,12},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tuple,{f,11},[{x,1}]}.
    {test,test_arity,{f,11},[{x,1},2]}.
    {allocate_heap,1,4,2}.
    {move,{x,0},{y,0}}.
    {get_tuple_element,{x,1},0,{x,0}}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{x,1},{x,0},{x,1}}.
    {move,{integer,2},{x,0}}.
    {call_ext,2,{extfunc,lists,duplicate,2}}.
    {swap,{y,0},{x,0}}.
    {call,1,{f,10}}. % '-reverse/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,{t_list,{t_list,{t_cons,any,nil},nil},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,11}.
    {call_only,1,{f,10}}. % '-reverse/1-lc$^0/1-0-'/1
  {label,12}.
    {test,is_nil,{f,13},[{x,0}]}.
    return.
  {label,13}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-run/1-lc$^0/1-0-', 1, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2413/next-probe/tuple_mapper.erl",
                     3}]}.
    {func_info,{atom,tuple_mapper},{atom,'-run/1-lc$^0/1-0-'},1}.
  {label,15}.
    {test,is_nonempty_list,{f,17},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tuple,{f,16},[{x,1}]}.
    {test,test_arity,{f,16},[{x,1},2]}.
    {allocate_heap,1,4,2}.
    {move,{x,0},{y,0}}.
    {get_tuple_element,{x,1},0,{x,0}}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {put_list,{x,1},nil,{x,1}}.
    {put_list,{x,0},{x,1},{x,1}}.
    {move,{integer,2},{x,0}}.
    {call_ext,2,{extfunc,lists,duplicate,2}}.
    {swap,{y,0},{x,0}}.
    {call,1,{f,15}}. % '-run/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,{t_list,{t_list,{t_cons,any,nil},nil},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,16}.
    {call_only,1,{f,15}}. % '-run/1-lc$^0/1-0-'/1
  {label,17}.
    {test,is_nil,{f,18},[{x,0}]}.
    return.
  {label,18}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
