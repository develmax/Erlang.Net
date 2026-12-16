{module, keyed_field}.  %% version = 0

{exports, [{keep,1},{module_info,0},{module_info,1},{run,1}]}.

{attributes, []}.

{labels, 16}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2504/next-probe/keyed_field.erl",
                     3}]}.
    {func_info,{atom,keyed_field},{atom,run},1}.
  {label,2}.
    {test,is_tuple,{f,1},[{x,0}]}.
    {test,test_arity,{f,1},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {select_val,{x,1},
                {f,6},
                {list,[{atom,aa},{f,5},{atom,bb},{f,4},{atom,cc},{f,3}]}}.
  {label,3}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{literal,"c"},{x,2}]}}.
    return.
  {label,4}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{literal,"b"},{x,2}]}}.
    return.
  {label,5}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{literal,"a"},{x,2}]}}.
    return.
  {label,6}.
    {test,is_atom,{f,7},[{x,1}]}.
    {allocate,1,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2504/next-probe/keyed_field.erl",
                     6}]}.
    {call_ext,1,{extfunc,erlang,atom_to_list,1}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{x,0},{y,0}]}}.
    {deallocate,1}.
    return.
  {label,7}.
    {test,is_list,{f,1},[{x,1}]}.
    return.


{function, keep, 1, 9}.
  {label,8}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2504/next-probe/keyed_field.erl",
                     8}]}.
    {func_info,{atom,keyed_field},{atom,keep},1}.
  {label,9}.
    {test,is_tuple,{f,8},[{x,0}]}.
    {test,test_arity,{f,8},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {test,is_eq_exact,{f,10},[{x,1},{atom,aa}]}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{literal,"a"},{x,2}]}}.
    return.
  {label,10}.
    {test,is_atom,{f,11},[{x,1}]}.
    {allocate,1,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2504/next-probe/keyed_field.erl",
                     9}]}.
    {call_ext,1,{extfunc,erlang,atom_to_list,1}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{x,0},{y,0}]}}.
    {deallocate,1}.
    return.
  {label,11}.
    {test,is_list,{f,8},[{x,1}]}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{x,2},{x,1}]}}.
    return.


{function, module_info, 0, 13}.
  {label,12}.
    {line,[]}.
    {func_info,{atom,keyed_field},{atom,module_info},0}.
  {label,13}.
    {move,{atom,keyed_field},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 15}.
  {label,14}.
    {line,[]}.
    {func_info,{atom,keyed_field},{atom,module_info},1}.
  {label,15}.
    {move,{x,0},{x,1}}.
    {move,{atom,keyed_field},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
