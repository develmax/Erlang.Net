{module, branch_effects}.  %% version = 0

{exports, [{format,3},
           {keep,1},
           {lookup,1},
           {module_info,0},
           {module_info,1},
           {record,2},
           {run,1}]}.

{attributes, []}.

{labels, 18}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2491/next-probe/branch_effects.erl",
                     3}]}.
    {func_info,{atom,branch_effects},{atom,run},1}.
  {label,2}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2491/next-probe/branch_effects.erl",
                     4}]}.
    {call_ext,1,{extfunc,branch_effects,lookup,1}}.
    {test,is_ge,{f,3},[{x,0},{integer,0}]}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2491/next-probe/branch_effects.erl",
                     7}]}.
    {call_ext,2,{extfunc,branch_effects,record,2}}.
    {line,[{location,"artifacts/beam-local/part-2491/next-probe/branch_effects.erl",
                     8}]}.
    {gc_bif,'-',{f,0},1,[{x,0},{integer,1}],{x,1}}.
    {move,{y,0},{x,0}}.
    {trim,1,0}.
    {call_ext,2,{extfunc,branch_effects,record,2}}.
    {move,{atom,true},{x,0}}.
    {deallocate,0}.
    return.
  {label,3}.
    {move,{atom,ignored},{x,1}}.
    {trim,1,0}.
    {move,{atom,skip},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2491/next-probe/branch_effects.erl",
                     11}]}.
    {call_ext,2,{extfunc,branch_effects,record,2}}.
    {move,{atom,false},{x,0}}.
    {deallocate,0}.
    return.


{function, keep, 1, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2491/next-probe/branch_effects.erl",
                     14}]}.
    {func_info,{atom,branch_effects},{atom,keep},1}.
  {label,5}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2491/next-probe/branch_effects.erl",
                     15}]}.
    {call_ext,1,{extfunc,branch_effects,lookup,1}}.
    {test,is_ge,{f,6},[{x,0},{integer,0}]}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2491/next-probe/branch_effects.erl",
                     17}]}.
    {call_ext,2,{extfunc,branch_effects,record,2}}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,6}.
    {move,{atom,ignored},{x,1}}.
    {move,{atom,skip},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2491/next-probe/branch_effects.erl",
                     18}]}.
    {call_ext,2,{extfunc,branch_effects,record,2}}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.


{function, format, 3, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2491/next-probe/branch_effects.erl",
                     20}]}.
    {func_info,{atom,branch_effects},{atom,format},3}.
  {label,8}.
    {test,is_tagged_tuple,{f,9},[{x,0},2,{atom,log}]}.
    {allocate,1,3}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {move,{x,2},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2491/next-probe/branch_effects.erl",
                     21}]}.
    {call_ext,2,{extfunc,io_lib,format,2}}.
    {get_tuple_element,{y,0},1,{x,1}}.
    {swap,{x,0},{x,1}}.
    {trim,1,0}.
    {call_ext,2,{extfunc,branch_effects,record,2}}.
    {move,{atom,ok},{x,0}}.
    {deallocate,0}.
    return.
  {label,9}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{x,1}}.
    {move,{atom,log},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2491/next-probe/branch_effects.erl",
                     24}]}.
    {call_ext,2,{extfunc,proplists,get_value,2}}.
    {swap,{y,1},{x,0}}.
    {move,{y,0},{x,1}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2491/next-probe/branch_effects.erl",
                     25}]}.
    {call_ext,2,{extfunc,io_lib,format,2}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {trim,1,0}.
    {call_ext,2,{extfunc,branch_effects,record,2}}.
    {move,{atom,ok},{x,0}}.
    {deallocate,0}.
    return.


{function, lookup, 1, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2491/next-probe/branch_effects.erl",
                     27}]}.
    {func_info,{atom,branch_effects},{atom,lookup},1}.
  {label,11}.
    {bif,get,{f,0},[{x,0}],{x,0}}.
    return.


{function, record, 2, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2491/next-probe/branch_effects.erl",
                     28}]}.
    {func_info,{atom,branch_effects},{atom,record},2}.
  {label,13}.
    {allocate_heap,1,3,2}.
    {move,{x,1},{y,0}}.
    {put_tuple2,{x,1},{list,[{x,0},{x,1}]}}.
    {move,{atom,last},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.


{function, module_info, 0, 15}.
  {label,14}.
    {line,[]}.
    {func_info,{atom,branch_effects},{atom,module_info},0}.
  {label,15}.
    {move,{atom,branch_effects},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 17}.
  {label,16}.
    {line,[]}.
    {func_info,{atom,branch_effects},{atom,module_info},1}.
  {label,17}.
    {move,{x,0},{x,1}}.
    {move,{atom,branch_effects},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
