{module, counted_visits}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,1}]}.

{attributes, []}.

{labels, 19}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2432/next-probe/counted_visits.erl",
                     3}]}.
    {func_info,{atom,counted_visits},{atom,run},1}.
  {label,2}.
    {bif,self,{f,0},[],{x,1}}.
    {move,{integer,0},{x,2}}.
    {call_only,3,{f,4}}. % visit/3


{function, visit, 3, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2432/next-probe/counted_visits.erl",
                     4}]}.
    {func_info,{atom,counted_visits},{atom,visit},3}.
  {label,4}.
    {'%',{var_info,{x,1},[{type,pid}]}}.
    {'%',{var_info,{x,2},[{type,{t_integer,{0,'+inf'}}}]}}.
    {test,is_nonempty_list,{f,7},[{x,0}]}.
    {get_list,{x,0},{x,3},{x,0}}.
    {test,is_eq_exact,{f,5},[{tr,{x,1},pid},{x,3}]}.
    {call_only,3,{f,4}}. % visit/3
  {label,5}.
    {allocate,4,4}.
    {move,{x,3},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {move,{atom,owner},{x,1}}.
    {move,{x,3},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2432/next-probe/counted_visits.erl",
                     6}]}.
    {call,2,{f,12}}. % query/2
    {test,is_tagged_tuple,{f,6},[{x,0},2,{atom,owner}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_eq_exact,{f,6},[{x,0},{tr,{y,3},pid}]}.
    {move,{atom,valid},{x,1}}.
    {move,{y,0},{x,0}}.
    {trim,1,3}.
    {line,[{location,"artifacts/beam-local/part-2432/next-probe/counted_visits.erl",
                     8}]}.
    {call,2,{f,14}}. % notify/2
    {line,[{location,"artifacts/beam-local/part-2432/next-probe/counted_visits.erl",
                     9}]}.
    {gc_bif,'+',{f,0},0,[{tr,{y,1},{t_integer,{0,'+inf'}}},{integer,1}],{x,2}}.
    {move,{y,2},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,3,{f,4},3}. % visit/3
  {label,6}.
    {move,{y,2},{x,2}}.
    {move,{y,3},{x,1}}.
    {move,{y,1},{x,0}}.
    {call_last,3,{f,4},4}. % visit/3
  {label,7}.
    {test,is_nil,{f,3},[{x,0}]}.
    {test,is_eq_exact,{f,8},[{tr,{x,2},{t_integer,{0,'+inf'}}},{integer,0}]}.
    {move,{atom,none},{x,0}}.
    return.
  {label,8}.
    {call_only,0,{f,10}}. % complete/0


{function, complete, 0, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2432/next-probe/counted_visits.erl",
                     14}]}.
    {func_info,{atom,counted_visits},{atom,complete},0}.
  {label,10}.
    {move,{atom,done},{x,0}}.
    return.


{function, query, 2, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2432/next-probe/counted_visits.erl",
                     15}]}.
    {func_info,{atom,counted_visits},{atom,query},2}.
  {label,12}.
    {'%',{var_info,{x,1},[{type,{t_atom,[owner]}}]}}.
    return.


{function, notify, 2, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2432/next-probe/counted_visits.erl",
                     16}]}.
    {func_info,{atom,counted_visits},{atom,notify},2}.
  {label,14}.
    {'%',{var_info,{x,1},[{type,{t_atom,[valid]}}]}}.
    {allocate_heap,0,3,1}.
    {bif,self,{f,0},[],{x,1}}.
    {put_tuple2,{x,0},{list,[{atom,valid},{x,0}]}}.
    {swap,{x,0},{x,1}}.
    send.
    {deallocate,0}.
    return.


{function, module_info, 0, 16}.
  {label,15}.
    {line,[]}.
    {func_info,{atom,counted_visits},{atom,module_info},0}.
  {label,16}.
    {move,{atom,counted_visits},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 18}.
  {label,17}.
    {line,[]}.
    {func_info,{atom,counted_visits},{atom,module_info},1}.
  {label,18}.
    {move,{x,0},{x,1}}.
    {move,{atom,counted_visits},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
