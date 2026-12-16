{module, caught_payload}.  %% version = 0

{exports, [{keep,1},{module_info,0},{module_info,1},{run,1}]}.

{attributes, []}.

{labels, 14}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2496/next-probe/caught_payload.erl",
                     3}]}.
    {func_info,{atom,caught_payload},{atom,run},1}.
  {label,2}.
    {test,is_binary,{f,3},[{x,0}]}.
    {call_ext_only,1,{extfunc,erlang,binary_to_list,1}}.
  {label,3}.
    {allocate_heap,2,2,1}.
    {move,{x,0},{y,0}}.
    {put_list,{x,0},nil,{x,1}}.
    {'catch',{y,1},{f,4}}.
    {move,{literal,"~s"},{x,0}}.
    {line,[{scope,[2]},
           {location,"artifacts/beam-local/part-2496/next-probe/caught_payload.erl",
                     5}]}.
    {call_ext,2,{extfunc,io_lib,format,2}}.
  {label,4}.
    {catch_end,{y,1}}.
    {test,is_tagged_tuple,{f,5},[{x,0},2,{atom,'EXIT'}]}.
    {test_heap,2,0}.
    {put_list,{y,0},nil,{x,1}}.
    {trim,2,0}.
    {move,{literal,"~p"},{x,0}}.
    {line,[{scope,[1,2]},
           {location,"artifacts/beam-local/part-2496/next-probe/caught_payload.erl",
                     6}]}.
    {call_ext,2,{extfunc,io_lib,format,2}}.
    {call_ext_last,1,{extfunc,lists,flatten,1},0}.
  {label,5}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2496/next-probe/caught_payload.erl",
                     7}]}.
    {call_ext_last,1,{extfunc,lists,flatten,1},2}.


{function, keep, 1, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2496/next-probe/caught_payload.erl",
                     9}]}.
    {func_info,{atom,caught_payload},{atom,keep},1}.
  {label,7}.
    {allocate_heap,2,2,1}.
    {move,{x,0},{y,0}}.
    {put_list,{x,0},nil,{x,1}}.
    {'catch',{y,1},{f,8}}.
    {move,{literal,"~s"},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2496/next-probe/caught_payload.erl",
                     10}]}.
    {call_ext,2,{extfunc,io_lib,format,2}}.
  {label,8}.
    {catch_end,{y,1}}.
    {test,is_tagged_tuple,{f,9},[{x,0},2,{atom,'EXIT'}]}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{atom,failed},{y,0}]}}.
    {deallocate,2}.
    return.
  {label,9}.
    {test_heap,4,1}.
    {put_tuple2,{x,0},{list,[{atom,ok},{y,0},{x,0}]}}.
    {deallocate,2}.
    return.


{function, module_info, 0, 11}.
  {label,10}.
    {line,[]}.
    {func_info,{atom,caught_payload},{atom,module_info},0}.
  {label,11}.
    {move,{atom,caught_payload},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 13}.
  {label,12}.
    {line,[]}.
    {func_info,{atom,caught_payload},{atom,module_info},1}.
  {label,13}.
    {move,{x,0},{x,1}}.
    {move,{atom,caught_payload},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
