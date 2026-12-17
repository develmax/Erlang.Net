{module, dead_spills}.  %% version = 0

{exports, [{live,5},{module_info,0},{module_info,1},{run,5}]}.

{attributes, []}.

{labels, 21}.


{function, run, 5, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2486/next-probe/dead_spills.erl",
                     3}]}.
    {func_info,{atom,dead_spills},{atom,run},5}.
  {label,2}.
    {select_val,{x,0},
                {f,1},
                {list,[{atom,pair},
                       {f,5},
                       {atom,rest},
                       {f,4},
                       {atom,skip},
                       {f,3}]}}.
  {label,3}.
    {allocate_heap,0,4,5}.
    {bif,get,{f,0},[{atom,key}],{x,0}}.
    {put_list,{x,4},nil,{x,1}}.
    {put_list,{x,3},{x,1},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2486/next-probe/dead_spills.erl",
                     4}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{atom,skipped},{x,0}}.
    {call_last,1,{f,12},0}. % finish/1
  {label,4}.
    {move,{x,1},{x,0}}.
    {move,{x,2},{x,1}}.
    {move,{x,3},{x,2}}.
    {move,{x,4},{x,3}}.
    {call_only,4,{f,16}}. % rest/4
  {label,5}.
    {move,{x,1},{x,0}}.
    {move,{x,2},{x,1}}.
    {call_only,2,{f,14}}. % keep/2


{function, live, 5, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2486/next-probe/dead_spills.erl",
                     8}]}.
    {func_info,{atom,dead_spills},{atom,live},5}.
  {label,7}.
    {select_val,{x,0},
                {f,6},
                {list,[{atom,pair},
                       {f,10},
                       {atom,rest},
                       {f,9},
                       {atom,skip},
                       {f,8}]}}.
  {label,8}.
    {allocate_heap,1,4,5}.
    {move,{x,3},{y,0}}.
    {bif,get,{f,0},[{atom,key}],{x,0}}.
    {put_list,{x,4},nil,{x,1}}.
    {put_list,{x,3},{x,1},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2486/next-probe/dead_spills.erl",
                     9}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,0},{x,0}}.
    {call_last,1,{f,12},1}. % finish/1
  {label,9}.
    {move,{x,1},{x,0}}.
    {move,{x,2},{x,1}}.
    {move,{x,3},{x,2}}.
    {move,{x,4},{x,3}}.
    {call_only,4,{f,16}}. % rest/4
  {label,10}.
    {move,{x,1},{x,0}}.
    {move,{x,2},{x,1}}.
    {call_only,2,{f,14}}. % keep/2


{function, finish, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2486/next-probe/dead_spills.erl",
                     13}]}.
    {func_info,{atom,dead_spills},{atom,finish},1}.
  {label,12}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,done},{x,0}]}}.
    return.


{function, keep, 2, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2486/next-probe/dead_spills.erl",
                     14}]}.
    {func_info,{atom,dead_spills},{atom,keep},2}.
  {label,14}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, rest, 4, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2486/next-probe/dead_spills.erl",
                     15}]}.
    {func_info,{atom,dead_spills},{atom,rest},4}.
  {label,16}.
    {test_heap,8,4}.
    {put_list,{x,3},nil,{x,3}}.
    {put_list,{x,2},{x,3},{x,2}}.
    {put_list,{x,1},{x,2},{x,1}}.
    {put_list,{x,0},{x,1},{x,0}}.
    return.


{function, module_info, 0, 18}.
  {label,17}.
    {line,[]}.
    {func_info,{atom,dead_spills},{atom,module_info},0}.
  {label,18}.
    {move,{atom,dead_spills},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 20}.
  {label,19}.
    {line,[]}.
    {func_info,{atom,dead_spills},{atom,module_info},1}.
  {label,20}.
    {move,{x,0},{x,1}}.
    {move,{atom,dead_spills},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
