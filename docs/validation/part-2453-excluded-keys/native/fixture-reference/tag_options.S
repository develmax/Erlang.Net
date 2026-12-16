{module, tag_options}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,1},{step,2}]}.

{attributes, []}.

{labels, 17}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2453/next-probe/tag_options.erl",
                     3}]}.
    {func_info,{atom,tag_options},{atom,run},1}.
  {label,2}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,13},0,0,{x,1},{list,[]}}.
    {move,{x,0},{x,2}}.
    {move,{x,1},{x,0}}.
    {move,nil,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2453/next-probe/tag_options.erl",
                     4}]}.
    {call_ext_only,3,{extfunc,lists,foldl,3}}.


{function, step, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2453/next-probe/tag_options.erl",
                     10}]}.
    {func_info,{atom,tag_options},{atom,step},2}.
  {label,4}.
    {test,is_tuple,{f,7},[{x,0}]}.
    {test,test_arity,{f,7},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,2}}.
    {select_val,{x,2},
                {f,5},
                {list,[{atom,blue},
                       {f,7},
                       {atom,green},
                       {f,7},
                       {atom,red},
                       {f,7}]}}.
  {label,5}.
    {allocate,2,3}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,2},{x,0}}.
    {move,{x,1},{x,2}}.
    {move,{integer,1},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2453/next-probe/tag_options.erl",
                     13}]}.
    {call_ext,3,{extfunc,lists,keymember,3}}.
    {test,is_eq_exact,{f,6},[{x,0},{atom,true}]}.
    {move,{y,0},{x,0}}.
    {deallocate,2}.
    return.
  {label,6}.
    {test_heap,2,0}.
    {put_list,{y,1},{y,0},{x,0}}.
    {deallocate,2}.
    return.
  {label,7}.
    {move,{x,1},{x,0}}.
    return.


{function, module_info, 0, 9}.
  {label,8}.
    {line,[]}.
    {func_info,{atom,tag_options},{atom,module_info},0}.
  {label,9}.
    {move,{atom,tag_options},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 11}.
  {label,10}.
    {line,[]}.
    {func_info,{atom,tag_options},{atom,module_info},1}.
  {label,11}.
    {move,{x,0},{x,1}}.
    {move,{atom,tag_options},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-run/1-fun-0-', 2, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2453/next-probe/tag_options.erl",
                     4}]}.
    {func_info,{atom,tag_options},{atom,'-run/1-fun-0-'},2}.
  {label,13}.
    {test,is_tuple,{f,16},[{x,0}]}.
    {test,test_arity,{f,16},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,2}}.
    {select_val,{x,2},
                {f,14},
                {list,[{atom,alpha},
                       {f,16},
                       {atom,beta},
                       {f,16},
                       {atom,gamma},
                       {f,16}]}}.
  {label,14}.
    {allocate,2,3}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,2},{x,0}}.
    {move,{x,1},{x,2}}.
    {move,{integer,1},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2453/next-probe/tag_options.erl",
                     7}]}.
    {call_ext,3,{extfunc,lists,keymember,3}}.
    {test,is_eq_exact,{f,15},[{x,0},{atom,true}]}.
    {move,{y,1},{x,0}}.
    {deallocate,2}.
    return.
  {label,15}.
    {test_heap,2,0}.
    {put_list,{y,0},{y,1},{x,0}}.
    {deallocate,2}.
    return.
  {label,16}.
    {move,{x,1},{x,0}}.
    return.
