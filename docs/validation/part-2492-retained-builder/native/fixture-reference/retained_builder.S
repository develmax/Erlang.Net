{module, retained_builder}.  %% version = 0

{exports, [{create,3},
           {keep,2},
           {module_info,0},
           {module_info,1},
           {owner,1},
           {record,1},
           {run,2},
           {send,3},
           {tail,2}]}.

{attributes, []}.

{labels, 19}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2492/next-probe/retained_builder.erl",
                     3}]}.
    {func_info,{atom,retained_builder},{atom,run},2}.
  {label,2}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2492/next-probe/retained_builder.erl",
                     4}]}.
    {call_ext,1,{extfunc,retained_builder,owner,1}}.
    {swap,{y,1},{x,0}}.
    {move,{y,0},{x,2}}.
    {move,{integer,0},{x,1}}.
    {init_yregs,{list,[{y,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2492/next-probe/retained_builder.erl",
                     5}]}.
    {call_ext,3,{extfunc,retained_builder,create,3}}.
    {move,{x,0},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2492/next-probe/retained_builder.erl",
                     6}]}.
    {call_ext,1,{extfunc,retained_builder,record,1}}.
    {move,{y,0},{x,1}}.
    {move,{literal,[silent]},{x,2}}.
    {move,{y,1},{x,0}}.
    {move,{y,0},{y,1}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2492/next-probe/retained_builder.erl",
                     7}]}.
    {call_ext,3,{extfunc,retained_builder,send,3}}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.


{function, tail, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2492/next-probe/retained_builder.erl",
                     9}]}.
    {func_info,{atom,retained_builder},{atom,tail},2}.
  {label,4}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2492/next-probe/retained_builder.erl",
                     10}]}.
    {call_ext,1,{extfunc,retained_builder,owner,1}}.
    {test_heap,5,1}.
    {put_tuple2,{x,1},{list,[{atom,input},{y,0}]}}.
    {put_list,{x,1},nil,{x,2}}.
    {swap,{y,1},{x,0}}.
    {move,{integer,0},{x,1}}.
    {init_yregs,{list,[{y,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2492/next-probe/retained_builder.erl",
                     11}]}.
    {call_ext,3,{extfunc,retained_builder,create,3}}.
    {move,{x,0},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2492/next-probe/retained_builder.erl",
                     12}]}.
    {call_ext,1,{extfunc,retained_builder,record,1}}.
    {move,{y,0},{x,1}}.
    {move,{literal,[silent]},{x,2}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2492/next-probe/retained_builder.erl",
                     13}]}.
    {call_ext_last,3,{extfunc,retained_builder,send,3},2}.


{function, keep, 2, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2492/next-probe/retained_builder.erl",
                     14}]}.
    {func_info,{atom,retained_builder},{atom,keep},2}.
  {label,6}.
    {allocate,3,2}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {line,[{location,"artifacts/beam-local/part-2492/next-probe/retained_builder.erl",
                     15}]}.
    {call_ext,1,{extfunc,retained_builder,owner,1}}.
    {swap,{y,2},{x,0}}.
    {move,{y,1},{x,2}}.
    {move,{integer,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2492/next-probe/retained_builder.erl",
                     16}]}.
    {call_ext,3,{extfunc,retained_builder,create,3}}.
    {move,{x,0},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2492/next-probe/retained_builder.erl",
                     17}]}.
    {call_ext,1,{extfunc,retained_builder,record,1}}.
    {move,{y,0},{x,1}}.
    {move,{literal,[silent]},{x,2}}.
    {move,{y,2},{x,0}}.
    {move,{y,1},{y,2}}.
    {trim,2,1}.
    {line,[{location,"artifacts/beam-local/part-2492/next-probe/retained_builder.erl",
                     18}]}.
    {call_ext,3,{extfunc,retained_builder,send,3}}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.


{function, owner, 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2492/next-probe/retained_builder.erl",
                     20}]}.
    {func_info,{atom,retained_builder},{atom,owner},1}.
  {label,8}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,owner},{x,0}]}}.
    return.


{function, create, 3, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2492/next-probe/retained_builder.erl",
                     21}]}.
    {func_info,{atom,retained_builder},{atom,create},3}.
  {label,10}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    return.


{function, record, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2492/next-probe/retained_builder.erl",
                     22}]}.
    {func_info,{atom,retained_builder},{atom,record},1}.
  {label,12}.
    {move,{x,0},{x,1}}.
    {move,{atom,last},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, send, 3, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2492/next-probe/retained_builder.erl",
                     23}]}.
    {func_info,{atom,retained_builder},{atom,send},3}.
  {label,14}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    return.


{function, module_info, 0, 16}.
  {label,15}.
    {line,[]}.
    {func_info,{atom,retained_builder},{atom,module_info},0}.
  {label,16}.
    {move,{atom,retained_builder},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 18}.
  {label,17}.
    {line,[]}.
    {func_info,{atom,retained_builder},{atom,module_info},1}.
  {label,18}.
    {move,{x,0},{x,1}}.
    {move,{atom,retained_builder},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
