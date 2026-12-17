{module, projected_prefix}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{open,1},{run,1}]}.

{attributes, []}.

{labels, 15}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2497/next-probe/projected_prefix.erl",
                     4}]}.
    {func_info,{atom,projected_prefix},{atom,run},1}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,0},3,{atom,row}]}.
    {call_only,1,{f,4}}. % change/1


{function, change, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2497/next-probe/projected_prefix.erl",
                     5}]}.
    {func_info,{atom,projected_prefix},{atom,change},1}.
  {label,4}.
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{1 => {t_atom,[row]}}}}]}}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2497/next-probe/projected_prefix.erl",
                     6}]}.
    {call,1,{f,9}}. % render/1
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {move,{x,0},{x,1}}.
    {move,{literal,"prefix: "},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2497/next-probe/projected_prefix.erl",
                     7}]}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {test_heap,4,1}.
    {update_record,{atom,copy},
                   3,
                   {tr,{y,0},{t_tuple,3,true,#{1 => {t_atom,[row]}}}},
                   {x,0},
                   {list,[3,{tr,{x,0},{t_list,any,nil}}]}}.
    {deallocate,1}.
    return.


{function, open, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2497/next-probe/projected_prefix.erl",
                     8}]}.
    {func_info,{atom,projected_prefix},{atom,open},1}.
  {label,6}.
    {test,is_tagged_tuple,{f,7},[{x,0},3,{atom,row}]}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2497/next-probe/projected_prefix.erl",
                     9}]}.
    {call,1,{f,9}}. % render/1
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {move,{x,0},{x,1}}.
    {move,{literal,"prefix: "},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2497/next-probe/projected_prefix.erl",
                     10}]}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {test_heap,4,1}.
    {update_record,{atom,copy},
                   3,
                   {tr,{y,0},{t_tuple,3,true,#{1 => {t_atom,[row]}}}},
                   {x,0},
                   {list,[3,{tr,{x,0},{t_list,any,nil}}]}}.
    {deallocate,1}.
    return.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2497/next-probe/projected_prefix.erl",
                     9}]}.
    {badrecord,{x,0}}.


{function, render, 1, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2497/next-probe/projected_prefix.erl",
                     11}]}.
    {func_info,{atom,projected_prefix},{atom,render},1}.
  {label,9}.
    {test,is_binary,{f,10},[{x,0}]}.
    {call_ext_only,1,{extfunc,erlang,binary_to_list,1}}.
  {label,10}.
    {allocate_heap,0,2,1}.
    {put_list,{x,0},nil,{x,1}}.
    {move,{literal,"~p"},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2497/next-probe/projected_prefix.erl",
                     12}]}.
    {call_ext,2,{extfunc,io_lib,format,2}}.
    {call_ext_last,1,{extfunc,lists,flatten,1},0}.


{function, module_info, 0, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,projected_prefix},{atom,module_info},0}.
  {label,12}.
    {move,{atom,projected_prefix},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 14}.
  {label,13}.
    {line,[]}.
    {func_info,{atom,projected_prefix},{atom,module_info},1}.
  {label,14}.
    {move,{x,0},{x,1}}.
    {move,{atom,projected_prefix},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
