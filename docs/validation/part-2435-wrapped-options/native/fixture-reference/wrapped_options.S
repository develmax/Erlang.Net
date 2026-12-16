{module, wrapped_options}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,4}]}.

{attributes, []}.

{labels, 16}.


{function, run, 4, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2435/next-probe/wrapped_options.erl",
                     5}]}.
    {func_info,{atom,wrapped_options},{atom,run},4}.
  {label,2}.
    {allocate,4,4}.
    {move,{x,3},{y,0}}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {move,{x,0},{y,3}}.
    {move,{atom,true},{x,1}}.
    {move,{atom,trap_exit},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2435/next-probe/wrapped_options.erl",
                     6}]}.
    {call_ext,2,{extfunc,erlang,process_flag,2}}.
    {test,is_tagged_tuple,{f,7},[{y,2},2,{atom,box}]}.
    {get_tuple_element,{y,2},1,{x,0}}.
    {test,is_tagged_tuple,{f,6},[{x,0},4,{atom,config}]}.
    {get_tuple_element,{x,0},2,{x,1}}.
    {test,is_eq_exact,{f,3},[{x,1},{atom,off}]}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{x,3}}.
    {move,{y,3},{x,0}}.
    {call_last,4,{f,9},4}. % simple/4
  {label,3}.
    {get_tuple_element,{x,0},3,{x,2}}.
    {test,is_tuple,{f,5},[{x,2}]}.
    {test,test_arity,{f,5},[{x,2},2]}.
    {get_tuple_element,{x,2},0,{x,3}}.
    {get_tuple_element,{x,2},1,{x,2}}.
    {test,is_eq_exact,{f,4},[{x,3},{atom,wrapper}]}.
    {test,is_nonempty_list,{f,4},[{x,2}]}.
    {get_list,{x,2},{x,4},{x,5}}.
    {test,is_nonempty_list,{f,4},[{x,5}]}.
    {get_list,{x,5},{x,6},{x,5}}.
    {test,is_nil,{f,4},[{x,5}]}.
    {test_heap,2,7}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {put_list,{x,0},nil,{x,0}}.
    {move,{x,4},{x,3}}.
    {move,{x,6},{x,4}}.
    {move,{y,0},{x,2}}.
    {move,{x,1},{x,5}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{x,6}}.
    {move,{y,3},{x,0}}.
    {call_last,7,{f,11},4}. % invoke/7
  {label,4}.
    {test_heap,2,4}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {put_list,{x,0},nil,{x,6}}.
    {move,{x,2},{x,4}}.
    {move,{y,0},{x,2}}.
    {move,{x,1},{x,5}}.
    {move,{y,1},{x,1}}.
    {move,{y,3},{x,0}}.
    {call_last,7,{f,11},4}. % invoke/7
  {label,5}.
    {test_heap,18,3}.
    {put_tuple2,{x,0},{list,[{atom,handler},{x,2}]}}.
    {put_tuple2,{x,1},{list,[{atom,mode},{x,1}]}}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    {put_tuple2,{x,0},{list,[{atom,keys},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,failed},{x,0}]}}.
    {put_tuple2,{x,1},{list,[{y,3},{x,0}]}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2435/next-probe/wrapped_options.erl",
                     12}]}.
    send.
    {deallocate,4}.
    return.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2435/next-probe/wrapped_options.erl",
                     8}]}.
    {badrecord,{x,0}}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2435/next-probe/wrapped_options.erl",
                     7}]}.
    {badrecord,{y,2}}.


{function, simple, 4, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2435/next-probe/wrapped_options.erl",
                     14}]}.
    {func_info,{atom,wrapped_options},{atom,simple},4}.
  {label,9}.
    {'%',{var_info,{x,3},
                   [{type,{t_tuple,4,true,
                                   #{1 => {t_atom,[config]},
                                     3 => {t_atom,[off]}}}}]}}.
    {test_heap,5,4}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2},{x,3}]}}.
    return.


{function, invoke, 7, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2435/next-probe/wrapped_options.erl",
                     15}]}.
    {func_info,{atom,wrapped_options},{atom,invoke},7}.
  {label,11}.
    {'%',{var_info,{x,6},[{type,{t_cons,any,nil}}]}}.
    {test_heap,8,7}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2},{x,3},{x,4},{x,5},{x,6}]}}.
    return.


{function, module_info, 0, 13}.
  {label,12}.
    {line,[]}.
    {func_info,{atom,wrapped_options},{atom,module_info},0}.
  {label,13}.
    {move,{atom,wrapped_options},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 15}.
  {label,14}.
    {line,[]}.
    {func_info,{atom,wrapped_options},{atom,module_info},1}.
  {label,15}.
    {move,{x,0},{x,1}}.
    {move,{atom,wrapped_options},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
