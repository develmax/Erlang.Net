{module, early_projection}.  %% version = 0

{exports, [{convert,2},
           {guarded,2},
           {module_info,0},
           {module_info,1},
           {transform,2}]}.

{attributes, []}.

{labels, 16}.


{function, convert, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2376/next-probe/early_projection.erl",
                     3}]}.
    {func_info,{atom,early_projection},{atom,convert},2}.
  {label,2}.
    {line,[{location,"artifacts/beam-local/part-2376/next-probe/early_projection.erl",
                     4}]}.
    {bif,element,{f,0},[{x,0},{x,1}],{x,2}}.
    {test,is_eq_exact,{f,3},[{x,2},{atom,keep}]}.
    {move,{x,1},{x,0}}.
    return.
  {label,3}.
    {allocate,2,3}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2376/next-probe/early_projection.erl",
                     6}]}.
    {call_ext,1,{extfunc,erlang,iolist_to_binary,1}}.
    {move,{y,0},{x,1}}.
    {move,{x,0},{x,2}}.
    {move,{y,1},{x,0}}.
    {call_ext_last,3,{extfunc,erlang,setelement,3},2}.


{function, transform, 2, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2376/next-probe/early_projection.erl",
                     8}]}.
    {func_info,{atom,early_projection},{atom,transform},2}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2376/next-probe/early_projection.erl",
                     9}]}.
    {bif,element,{f,0},[{x,1},{x,0}],{x,2}}.
    {test,is_nil,{f,6},[{x,2}]}.
    return.
  {label,6}.
    {allocate,2,3}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2376/next-probe/early_projection.erl",
                     11}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{x,2}}.
    {move,{y,0},{x,0}}.
    {call_ext_last,3,{extfunc,erlang,setelement,3},2}.


{function, guarded, 2, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2376/next-probe/early_projection.erl",
                     13}]}.
    {func_info,{atom,early_projection},{atom,guarded},2}.
  {label,8}.
    {allocate,3,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {'try',{y,2},{f,10}}.
    {line,[{location,"artifacts/beam-local/part-2376/next-probe/early_projection.erl",
                     14}]}.
    {bif,element,{f,0},[{x,0},{x,1}],{x,0}}.
    {try_end,{y,2}}.
    {test,is_eq_exact,{f,9},[{x,0},{atom,ignore}]}.
    {move,{x,1},{x,0}}.
    {deallocate,3}.
    return.
  {label,9}.
    {line,[{scope,[1]},
           {location,"artifacts/beam-local/part-2376/next-probe/early_projection.erl",
                     16}]}.
    {call_ext,1,{extfunc,erlang,iolist_to_binary,1}}.
    {move,{y,0},{x,1}}.
    {move,{x,0},{x,2}}.
    {move,{y,1},{x,0}}.
    {call_ext_last,3,{extfunc,erlang,setelement,3},3}.
  {label,10}.
    {try_case,{y,2}}.
    {test,is_eq_exact,
          {f,11},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
    {test,is_eq_exact,{f,11},[{x,1},{atom,badarg}]}.
    {move,{atom,rejected},{x,0}}.
    {deallocate,3}.
    return.
  {label,11}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.


{function, module_info, 0, 13}.
  {label,12}.
    {line,[]}.
    {func_info,{atom,early_projection},{atom,module_info},0}.
  {label,13}.
    {move,{atom,early_projection},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 15}.
  {label,14}.
    {line,[]}.
    {func_info,{atom,early_projection},{atom,module_info},1}.
  {label,15}.
    {move,{x,0},{x,1}}.
    {move,{atom,early_projection},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
