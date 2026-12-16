{module, nested_reference}.  %% version = 0

{exports, [{fetch,2},{module_info,0},{module_info,1},{run,2}]}.

{attributes, []}.

{labels, 13}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2498/next-probe/nested_reference.erl",
                     6}]}.
    {func_info,{atom,nested_reference},{atom,run},2}.
  {label,2}.
    {allocate,0,2}.
    {line,[{location,"artifacts/beam-local/part-2498/next-probe/nested_reference.erl",
                     7}]}.
    {call_ext,2,{extfunc,nested_reference,fetch,2}}.
    {test,is_tagged_tuple,{f,5},[{x,0},3,{atom,box}]}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {test,is_tagged_tuple,{f,4},[{x,0},3,{atom,node}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {test,is_tagged_tuple,{f,3},[{x,1},4,{atom,next}]}.
    {get_tuple_element,{x,1},2,{x,0}}.
    {get_tuple_element,{x,1},3,{x,1}}.
    {call_last,2,{f,2},0}. % run/2
  {label,3}.
    {deallocate,0}.
    return.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2498/next-probe/nested_reference.erl",
                     8}]}.
    {case_end,{x,0}}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2498/next-probe/nested_reference.erl",
                     7}]}.
    {badmatch,{x,0}}.


{function, fetch, 2, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2498/next-probe/nested_reference.erl",
                     12}]}.
    {func_info,{atom,nested_reference},{atom,fetch},2}.
  {label,7}.
    {test,is_eq_exact,{f,8},[{x,0},{atom,missing}]}.
    return.
  {label,8}.
    {test_heap,4,2}.
    {put_tuple2,{x,0},{list,[{atom,box},{x,0},{x,1}]}}.
    return.


{function, module_info, 0, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,nested_reference},{atom,module_info},0}.
  {label,10}.
    {move,{atom,nested_reference},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,nested_reference},{atom,module_info},1}.
  {label,12}.
    {move,{x,0},{x,1}}.
    {move,{atom,nested_reference},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
