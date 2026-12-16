{module, projected_calls}.  %% version = 0

{exports, [{finish,2},{lookup,1},{module_info,0},{module_info,1}]}.

{attributes, []}.

{labels, 22}.


{function, lookup, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2454/next-probe/projected_calls.erl",
                     4}]}.
    {func_info,{atom,projected_calls},{atom,lookup},1}.
  {label,2}.
    {allocate,2,1}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,0},{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2454/next-probe/projected_calls.erl",
                     5}]}.
    {call,1,{f,11}}. % get_item/1
    {move,{x,0},{y,0}}.
    {test,is_tagged_tuple,{f,3},[{x,0},2,{atom,found}]}.
    {move,{y,1},{x,1}}.
    {init_yregs,{list,[{y,1}]}}.
    {move,{atom,open},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2454/next-probe/projected_calls.erl",
                     7}]}.
    {call,2,{f,15}}. % key/2
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,#{1 => {t_atom,[a,b,open]}}}}]}}.
    {test_heap,2,1}.
    {get_tuple_element,{y,0},1,{y,1}}.
    {put_list,{y,1},nil,{x,2}}.
    {move,{integer,8},{x,3}}.
    {move,{literal,"opened"},{x,1}}.
    {init_yregs,{list,[{y,0}]}}.
    {call,4,{f,17}}. % note/4
    {move,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2454/next-probe/projected_calls.erl",
                     8}]}.
    {call,1,{f,13}}. % value/1
    {test,is_tagged_tuple,{f,3},[{x,0},2,{atom,bad}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {test,is_tagged_tuple,{f,3},[{x,1},3,{atom,closed}]}.
    {get_tuple_element,{x,1},2,{x,2}}.
    {test,is_eq_exact,{f,3},[{x,2},{atom,absent}]}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {test,is_eq_exact,{f,3},[{x,1},{y,1}]}.
    {move,{literal,{bad,removed}},{x,0}}.
    {deallocate,2}.
    return.
  {label,3}.
    {deallocate,2}.
    return.


{function, finish, 2, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2454/next-probe/projected_calls.erl",
                     14}]}.
    {func_info,{atom,projected_calls},{atom,finish},2}.
  {label,5}.
    {test,is_tagged_tuple,{f,9},[{x,1},4,{atom,ctx}]}.
    {get_tuple_element,{x,1},2,{x,2}}.
    {select_val,{x,2},{f,8},{list,[{atom,left},{f,7},{atom,right},{f,6}]}}.
  {label,6}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {get_tuple_element,{x,1},3,{x,1}}.
    {move,{atom,b},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2454/next-probe/projected_calls.erl",
                     20}]}.
    {call,2,{f,15}}. % key/2
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,#{1 => {t_atom,[a,b,open]}}}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},nil,{x,2}}.
    {move,{integer,7},{x,3}}.
    {move,{literal,"right"},{x,1}}.
    {call,4,{f,17}}. % note/4
    {move,{y,0},{x,0}}.
    {call_last,1,{f,13},1}. % value/1
  {label,7}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {get_tuple_element,{x,1},3,{x,1}}.
    {move,{atom,a},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2454/next-probe/projected_calls.erl",
                     17}]}.
    {call,2,{f,15}}. % key/2
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,#{1 => {t_atom,[a,b,open]}}}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},nil,{x,2}}.
    {move,{integer,5},{x,3}}.
    {move,{literal,"left"},{x,1}}.
    {call,4,{f,17}}. % note/4
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2454/next-probe/projected_calls.erl",
                     18}]}.
    {call_ext_last,1,{extfunc,erlang,erase,1},1}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2454/next-probe/projected_calls.erl",
                     15}]}.
    {case_end,{x,2}}.
  {label,9}.
    {badrecord,{x,1}}.


{function, get_item, 1, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2454/next-probe/projected_calls.erl",
                     23}]}.
    {func_info,{atom,projected_calls},{atom,get_item},1}.
  {label,11}.
    {bif,get,{f,0},[{x,0}],{x,0}}.
    return.


{function, value, 1, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2454/next-probe/projected_calls.erl",
                     24}]}.
    {func_info,{atom,projected_calls},{atom,value},1}.
  {label,13}.
    {bif,get,{f,0},[{x,0}],{x,0}}.
    return.


{function, key, 2, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2454/next-probe/projected_calls.erl",
                     25}]}.
    {func_info,{atom,projected_calls},{atom,key},2}.
  {label,15}.
    {'%',{var_info,{x,0},[{type,{t_atom,[a,b,open]}}]}}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, note, 4, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2454/next-probe/projected_calls.erl",
                     26}]}.
    {func_info,{atom,projected_calls},{atom,note},4}.
  {label,17}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,#{1 => {t_atom,[a,b,open]}}}}]}}.
    {'%',{var_info,{x,1},[{type,{t_cons,{t_integer,{100,116}},nil}}]}}.
    {'%',{var_info,{x,2},[{type,{t_cons,any,nil}}]}}.
    {'%',{var_info,{x,3},[{type,{t_integer,{5,8}}}]}}.
    {test_heap,5,4}.
    {put_tuple2,{x,1},{list,[{x,0},{x,1},{x,2},{x,3}]}}.
    {move,{atom,latest},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, module_info, 0, 19}.
  {label,18}.
    {line,[]}.
    {func_info,{atom,projected_calls},{atom,module_info},0}.
  {label,19}.
    {move,{atom,projected_calls},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 21}.
  {label,20}.
    {line,[]}.
    {func_info,{atom,projected_calls},{atom,module_info},1}.
  {label,21}.
    {move,{x,0},{x,1}}.
    {move,{atom,projected_calls},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
