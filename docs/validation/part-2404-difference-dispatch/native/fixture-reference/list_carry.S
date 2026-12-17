{module, list_carry}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,3},{source,0}]}.

{attributes, []}.

{labels, 19}.


{function, run, 3, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2403/next-probe/list_carry.erl",
                     3}]}.
    {func_info,{atom,list_carry},{atom,run},3}.
  {label,2}.
    {test_heap,{alloc,[{words,2},{floats,0},{funs,1}]},3}.
    {make_fun3,{f,15},0,0,{x,1},{list,[{x,1},{x,2}]}}.
    {move,{x,0},{x,2}}.
    {move,{x,1},{x,0}}.
    {move,nil,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2403/next-probe/list_carry.erl",
                     4}]}.
    {call_ext_only,3,{extfunc,lists,foldl,3}}.


{function, source, 0, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2403/next-probe/list_carry.erl",
                     5}]}.
    {func_info,{atom,list_carry},{atom,source},0}.
  {label,4}.
    {move,{atom,src},{x,0}}.
    return.


{function, keep, 4, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2403/next-probe/list_carry.erl",
                     6}]}.
    {func_info,{atom,list_carry},{atom,keep},4}.
  {label,6}.
    {'%',{var_info,{x,1},[{type,{t_list,any,nil}}]}}.
    {test,is_nil,{f,7},[{tr,{x,1},{t_list,any,nil}}]}.
    {move,{x,3},{x,0}}.
    return.
  {label,7}.
    {allocate,3,4}.
    {move,{x,3},{y,0}}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {move,{atom,source},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2403/next-probe/list_carry.erl",
                     7}]}.
    {apply,0}.
    {move,{y,0},{x,3}}.
    {move,{y,1},{x,2}}.
    {move,{y,2},{x,1}}.
    {call_last,4,{f,9},3}. % push/4


{function, push, 4, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2403/next-probe/list_carry.erl",
                     8}]}.
    {func_info,{atom,list_carry},{atom,push},4}.
  {label,9}.
    {'%',{var_info,{x,1},[{type,{t_cons,any,nil}}]}}.
    {test_heap,6,4}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    {put_list,{x,0},{x,3},{x,0}}.
    return.


{function, module_info, 0, 11}.
  {label,10}.
    {line,[]}.
    {func_info,{atom,list_carry},{atom,module_info},0}.
  {label,11}.
    {move,{atom,list_carry},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 13}.
  {label,12}.
    {line,[]}.
    {func_info,{atom,list_carry},{atom,module_info},1}.
  {label,13}.
    {move,{x,0},{x,1}}.
    {move,{atom,list_carry},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-run/3-fun-0-', 4, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2403/next-probe/list_carry.erl",
                     4}]}.
    {func_info,{atom,list_carry},{atom,'-run/3-fun-0-'},4}.
  {label,15}.
    {test,is_tuple,{f,16},[{x,0}]}.
    {test,test_arity,{f,16},[{x,0},2]}.
    {allocate,3,4}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,3},{y,2}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {move,{x,2},{x,1}}.
    {call_ext,2,{extfunc,erlang,'--',2}}.
    {get_tuple_element,{y,0},0,{x,1}}.
    {move,{y,1},{x,3}}.
    {move,{y,2},{x,2}}.
    {swap,{x,0},{x,1}}.
    {call_last,4,{f,6},3}. % keep/4
  {label,16}.
    {call_only,2,{f,18}}. % '-run/3-inlined-0-'/2


{function, '-run/3-inlined-0-', 2, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2403/next-probe/list_carry.erl",
                     4}]}.
    {func_info,{atom,list_carry},{atom,'-run/3-inlined-0-'},2}.
  {label,18}.
    {jump,{f,17}}.
