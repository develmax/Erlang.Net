{module, retained_apply}.  %% version = 0

{exports, [{keep,4},
           {module_info,0},
           {module_info,1},
           {produce,2},
           {run,4},
           {store,4}]}.

{attributes, []}.

{labels, 13}.


{function, run, 4, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2493/next-probe/retained_apply.erl",
                     3}]}.
    {func_info,{atom,retained_apply},{atom,run},4}.
  {label,2}.
    {allocate,2,4}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,3},{x,1}}.
    {move,{atom,produce},{x,3}}.
    {line,[{location,"artifacts/beam-local/part-2493/next-probe/retained_apply.erl",
                     4}]}.
    {apply,2}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{y,1}}.
    {move,{y,0},{x,2}}.
    {move,nil,{x,3}}.
    {swap,{x,0},{x,1}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2493/next-probe/retained_apply.erl",
                     5}]}.
    {call_ext,4,{extfunc,retained_apply,store,4}}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.


{function, keep, 4, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2493/next-probe/retained_apply.erl",
                     7}]}.
    {func_info,{atom,retained_apply},{atom,keep},4}.
  {label,4}.
    {allocate,2,4}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,3},{x,1}}.
    {move,{atom,produce},{x,3}}.
    {line,[{location,"artifacts/beam-local/part-2493/next-probe/retained_apply.erl",
                     8}]}.
    {apply,2}.
    {move,{y,0},{x,2}}.
    {move,{x,0},{x,1}}.
    {move,nil,{x,3}}.
    {move,{y,1},{x,0}}.
    {move,{y,0},{y,1}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2493/next-probe/retained_apply.erl",
                     9}]}.
    {call_ext,4,{extfunc,retained_apply,store,4}}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.


{function, produce, 2, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2493/next-probe/retained_apply.erl",
                     11}]}.
    {func_info,{atom,retained_apply},{atom,produce},2}.
  {label,6}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, store, 4, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2493/next-probe/retained_apply.erl",
                     12}]}.
    {func_info,{atom,retained_apply},{atom,store},4}.
  {label,8}.
    {test_heap,5,4}.
    {put_tuple2,{x,1},{list,[{x,0},{x,1},{x,2},{x,3}]}}.
    {move,{atom,last},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, module_info, 0, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,retained_apply},{atom,module_info},0}.
  {label,10}.
    {move,{atom,retained_apply},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,retained_apply},{atom,module_info},1}.
  {label,12}.
    {move,{x,0},{x,1}}.
    {move,{atom,retained_apply},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
