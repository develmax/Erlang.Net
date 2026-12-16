{module, guarded_conversion}.  %% version = 0

{exports, [{keep,1},{module_info,0},{module_info,1},{run,1}]}.

{attributes, []}.

{labels, 15}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2490/next-probe/guarded_conversion.erl",
                     3}]}.
    {func_info,{atom,guarded_conversion},{atom,run},1}.
  {label,2}.
    {test,is_integer,{f,3},[{x,0}]}.
    {call_ext_only,1,{extfunc,erlang,integer_to_list,1}}.
  {label,3}.
    {test,is_nil,{f,4},[{x,0}]}.
    return.
  {label,4}.
    {test,is_nonempty_list,{f,6},[{x,0}]}.
    {allocate,2,1}.
    {move,{x,0},{y,0}}.
    {'try',{y,1},{f,5}}.
    {line,[{scope,[3]},
           {location,"artifacts/beam-local/part-2490/next-probe/guarded_conversion.erl",
                     6}]}.
    {call_ext,1,{extfunc,unicode,characters_to_list,1}}.
    {try_end,{y,1}}.
    {deallocate,2}.
    return.
  {label,5}.
    {try_case,{y,1}}.
    {test_heap,2,0}.
    {put_list,{y,0},nil,{x,1}}.
    {move,{literal,"~p"},{x,0}}.
    {line,[{scope,[3]},
           {location,"artifacts/beam-local/part-2490/next-probe/guarded_conversion.erl",
                     7}]}.
    {call_ext_last,2,{extfunc,io_lib,format,2},2}.
  {label,6}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,1}}.
    {move,{literal,"~p"},{x,0}}.
    {line,[{scope,[3]},
           {location,"artifacts/beam-local/part-2490/next-probe/guarded_conversion.erl",
                     8}]}.
    {call_ext_only,2,{extfunc,io_lib,format,2}}.


{function, keep, 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2490/next-probe/guarded_conversion.erl",
                     9}]}.
    {func_info,{atom,guarded_conversion},{atom,keep},1}.
  {label,8}.
    {test,is_list,{f,10},[{x,0}]}.
    {allocate,2,1}.
    {move,{x,0},{y,0}}.
    {'try',{y,1},{f,9}}.
    {line,[{location,"artifacts/beam-local/part-2490/next-probe/guarded_conversion.erl",
                     10}]}.
    {call_ext,1,{extfunc,unicode,characters_to_list,1}}.
    {try_end,{y,1}}.
    {deallocate,2}.
    return.
  {label,9}.
    {try_case,{y,1}}.
    {test_heap,2,0}.
    {put_list,{y,0},nil,{x,1}}.
    {move,{literal,"~p"},{x,0}}.
    {line,[{scope,[3]},
           {location,"artifacts/beam-local/part-2490/next-probe/guarded_conversion.erl",
                     11}]}.
    {call_ext_last,2,{extfunc,io_lib,format,2},2}.
  {label,10}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,1}}.
    {move,{literal,"~p"},{x,0}}.
    {line,[{scope,[3]},
           {location,"artifacts/beam-local/part-2490/next-probe/guarded_conversion.erl",
                     12}]}.
    {call_ext_only,2,{extfunc,io_lib,format,2}}.


{function, module_info, 0, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,guarded_conversion},{atom,module_info},0}.
  {label,12}.
    {move,{atom,guarded_conversion},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 14}.
  {label,13}.
    {line,[]}.
    {func_info,{atom,guarded_conversion},{atom,module_info},1}.
  {label,14}.
    {move,{x,0},{x,1}}.
    {move,{atom,guarded_conversion},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
