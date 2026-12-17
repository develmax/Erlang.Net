{module, bif_products}.  %% version = 0

{exports, [{keep,1},{make,0},{module_info,0},{module_info,1},{read,3},{run,2}]}.

{attributes, []}.

{labels, 16}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2477/next-probe/bif_products.erl",
                     3}]}.
    {func_info,{atom,bif_products},{atom,run},2}.
  {label,2}.
    {bif,element,{f,0},[{integer,1},{x,0}],{x,0}}.
    {test_heap,2,2}.
    {put_list,{x,0},{x,1},{x,0}}.
    return.


{function, make, 0, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2477/next-probe/bif_products.erl",
                     4}]}.
    {func_info,{atom,bif_products},{atom,make},0}.
  {label,4}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},0}.
    {make_fun3,{f,15},0,0,{x,0},{list,[]}}.
    {'%',{var_info,{x,0},[{fun_type,{t_cons,any,any}}]}}.
    return.


{function, keep, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2477/next-probe/bif_products.erl",
                     5}]}.
    {func_info,{atom,bif_products},{atom,keep},1}.
  {label,6}.
    {bif,element,{f,0},[{integer,1},{x,0}],{x,1}}.
    {test_heap,2,2}.
    {put_list,{x,1},{x,0},{x,0}}.
    return.


{function, read, 3, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2477/next-probe/bif_products.erl",
                     6}]}.
    {func_info,{atom,bif_products},{atom,read},3}.
  {label,8}.
    {test,is_tagged_tuple,{f,9},[{x,0},2,{atom,value}]}.
    {test_heap,4,3}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {bif,get,{f,0},[{x,0}],{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,yes},{x,0},{x,2}]}}.
    return.
  {label,9}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{atom,no},{atom,missing},{x,2}]}}.
    return.


{function, module_info, 0, 11}.
  {label,10}.
    {line,[]}.
    {func_info,{atom,bif_products},{atom,module_info},0}.
  {label,11}.
    {move,{atom,bif_products},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 13}.
  {label,12}.
    {line,[]}.
    {func_info,{atom,bif_products},{atom,module_info},1}.
  {label,13}.
    {move,{x,0},{x,1}}.
    {move,{atom,bif_products},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-make/0-fun-0-', 2, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2477/next-probe/bif_products.erl",
                     4}]}.
    {func_info,{atom,bif_products},{atom,'-make/0-fun-0-'},2}.
  {label,15}.
    {bif,element,{f,0},[{integer,2},{x,0}],{x,0}}.
    {test_heap,2,2}.
    {put_list,{x,0},{x,1},{x,0}}.
    return.
