{module, pair_accum}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,2}]}.

{attributes, []}.

{labels, 11}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2415/next-probe/pair_accum.erl",
                     3}]}.
    {func_info,{atom,pair_accum},{atom,run},2}.
  {label,2}.
    {test,is_nonempty_list,{f,5},[{x,0}]}.
    {get_list,{x,0},{x,2},{x,3}}.
    {test,is_tuple,{f,1},[{x,2}]}.
    {test,test_arity,{f,1},[{x,2},2]}.
    {allocate,4,4}.
    {move,{x,3},{y,2}}.
    {move,{x,1},{y,3}}.
    {get_tuple_element,{x,2},0,{y,1}}.
    {get_tuple_element,{x,2},1,{y,0}}.
    {move,{literal,[{a,{a,1}},{b,{b,2}},{c,unknown}]},{x,1}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2415/next-probe/pair_accum.erl",
                     4}]}.
    {call_ext,2,{extfunc,proplists,get_value,2}}.
    {test,is_tuple,{f,6},[{x,0}]}.
    {test,test_arity,{f,6},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {select_val,{x,1},{f,6},{list,[{atom,a},{f,4},{atom,b},{f,3}]}}.
  {label,3}.
    {test_heap,7,3}.
    {put_tuple2,{x,0},{list,[{atom,bad_item},{y,0},{x,2}]}}.
    {put_tuple2,{x,0},{list,[{atom,failed},{x,0}]}}.
    {deallocate,4}.
    return.
  {label,4}.
    {test_heap,5,3}.
    {put_tuple2,{x,0},{list,[{y,1},{x,2}]}}.
    {put_list,{x,0},{y,3},{x,1}}.
    {move,{y,2},{x,0}}.
    {call_last,2,{f,2},4}. % run/2
  {label,5}.
    {test,is_nil,{f,1},[{x,0}]}.
    {allocate,0,2}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2415/next-probe/pair_accum.erl",
                     8}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,done},{x,0}]}}.
    {deallocate,0}.
    return.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2415/next-probe/pair_accum.erl",
                     4}]}.
    {case_end,{x,0}}.


{function, module_info, 0, 8}.
  {label,7}.
    {line,[]}.
    {func_info,{atom,pair_accum},{atom,module_info},0}.
  {label,8}.
    {move,{atom,pair_accum},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,pair_accum},{atom,module_info},1}.
  {label,10}.
    {move,{x,0},{x,1}}.
    {move,{atom,pair_accum},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
