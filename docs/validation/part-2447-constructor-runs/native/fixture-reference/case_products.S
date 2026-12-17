{module, case_products}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,1}]}.

{attributes, []}.

{labels, 13}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2447/construct-probe/case_products.erl",
                     3}]}.
    {func_info,{atom,case_products},{atom,run},1}.
  {label,2}.
    {test,is_tuple,{f,8},[{x,0}]}.
    {test,test_arity,{f,1},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_atom,{f,1},[{x,1}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {select_val,{x,0},{f,5},{list,[{atom,high},{f,4},{atom,low},{f,3}]}}.
  {label,3}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,1},nil]}}.
    return.
  {label,4}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,1},{literal,[{[first,second],[],[]}]}]}}.
    return.
  {label,5}.
    {test,is_integer,{f,6},[{x,0}]}.
    {test_heap,14,2}.
    {put_tuple2,{x,0},{list,[{atom,lt},{x,0}]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,0},{list,[{literal,[first,second]},{x,0},nil]}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_tuple2,{x,0},{list,[{x,1},{x,0}]}}.
    return.
  {label,6}.
    {test,is_eq_exact,{f,7},[{x,0},{atom,none}]}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,1},{atom,none}]}}.
    return.
  {label,7}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_value},{x,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2447/construct-probe/case_products.erl",
                     14}]}.
    {call_ext_only,1,{extfunc,erlang,exit,1}}.
  {label,8}.
    {test,is_eq_exact,{f,1},[{x,0},{atom,none}]}.
    {move,{literal,{none,none}},{x,0}}.
    return.


{function, module_info, 0, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,case_products},{atom,module_info},0}.
  {label,10}.
    {move,{atom,case_products},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,case_products},{atom,module_info},1}.
  {label,12}.
    {move,{x,0},{x,1}}.
    {move,{atom,case_products},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
