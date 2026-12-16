{module, guarded_row}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,5}]}.

{attributes, []}.

{labels, 27}.


{function, run, 5, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2420/next-probe/guarded_row.erl",
                     5}]}.
    {func_info,{atom,guarded_row},{atom,run},5}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,1},4,{atom,row}]}.
    {call_only,5,{f,4}}. % route/5


{function, route, 5, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2420/next-probe/guarded_row.erl",
                     6}]}.
    {func_info,{atom,guarded_row},{atom,route},5}.
  {label,4}.
    {'%',{var_info,{x,1},[{type,{t_tuple,4,true,#{1 => {t_atom,[row]}}}}]}}.
    {get_tuple_element,{x,1},1,{x,5}}.
    {get_tuple_element,{x,1},3,{x,6}}.
    {test,is_eq_exact,{f,11},[{x,5},{atom,off}]}.
    {test,is_tagged_tuple,{f,6},[{x,4},3,{atom,cfg}]}.
    {get_tuple_element,{x,4},2,{x,5}}.
    {select_val,{x,5},{f,6},{list,[{atom,brief},{f,5},{atom,long},{f,5}]}}.
  {label,5}.
    {swap,{x,2},{x,4}}.
    {move,{x,0},{x,5}}.
    {move,{x,1},{x,0}}.
    {move,{x,3},{x,1}}.
    {move,{x,6},{x,3}}.
    {call_only,6,{f,22}}. % forward/6
  {label,6}.
    {allocate,4,7}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{x,6},{y,2}}.
    {move,{x,2},{y,3}}.
    {move,{x,4},{x,2}}.
    {move,{x,1},{x,0}}.
    {move,{x,3},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2420/next-probe/guarded_row.erl",
                     9}]}.
    {call,3,{f,14}}. % query/3
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{2 => {t_atom,[other,primary]},
                                     3 => {t_atom,[f,none]}}}}]}}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},2,{y,1}}.
    {select_val,{x,1},{f,9},{list,[{atom,ignore},{f,8},{atom,key},{f,7}]}}.
  {label,7}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_eq_exact,
          {f,9},
          [{tr,{x,0},{t_atom,[other,primary]}},{atom,primary}]}.
    {move,{literal,"first"},{y,0}}.
    {jump,{f,10}}.
  {label,8}.
    {move,{atom,ok},{x,0}}.
    {deallocate,4}.
    return.
  {label,9}.
    {move,{literal,"second"},{y,0}}.
  {label,10}.
    {move,{y,3},{x,2}}.
    {move,{y,2},{x,0}}.
    {move,{y,0},{y,3}}.
    {move,{y,1},{y,2}}.
    {trim,2,2}.
    {line,[{location,"artifacts/beam-local/part-2420/next-probe/guarded_row.erl",
                     13}]}.
    {call,3,{f,18}}. % convert/3
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{}}}]}}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,3,{f,20},2}. % pack/3
  {label,11}.
    {test,is_tagged_tuple,{f,12},[{x,4},3,{atom,cfg}]}.
    {test_heap,4,7}.
    {update_record,{atom,reuse},
                   3,
                   {tr,{x,4},{t_tuple,3,true,#{1 => {t_atom,[cfg]}}}},
                   {x,4},
                   {list,[3,{atom,long}]}}.
    {swap,{x,2},{x,4}}.
    {move,{x,0},{x,5}}.
    {move,{x,1},{x,0}}.
    {move,{x,3},{x,1}}.
    {move,{x,6},{x,3}}.
    {call_only,6,{f,22}}. % forward/6
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2420/next-probe/guarded_row.erl",
                     16}]}.
    {badrecord,{x,4}}.


{function, query, 3, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2420/next-probe/guarded_row.erl",
                     18}]}.
    {func_info,{atom,guarded_row},{atom,query},3}.
  {label,14}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,4,true,
                                   #{1 => {t_atom,[row]},
                                     2 => {t_atom,[off]}}}}]}}.
    {test,is_nonempty_list,{f,15},[{x,2}]}.
    {get_tl,{x,2},{x,0}}.
    {test,is_nil,{f,16},[{x,0}]}.
    {test_heap,4,2}.
    {put_tuple2,{x,0},{list,[{x,1},{atom,primary},{atom,f}]}}.
    return.
  {label,15}.
    {test,is_nil,{f,16},[{x,2}]}.
    {move,{literal,{ignore,primary,none}},{x,0}}.
    return.
  {label,16}.
    {test_heap,4,2}.
    {put_tuple2,{x,0},{list,[{x,1},{atom,other},{atom,f}]}}.
    return.


{function, convert, 3, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2420/next-probe/guarded_row.erl",
                     19}]}.
    {func_info,{atom,guarded_row},{atom,convert},3}.
  {label,18}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    return.


{function, pack, 3, 20}.
  {label,19}.
    {line,[{location,"artifacts/beam-local/part-2420/next-probe/guarded_row.erl",
                     20}]}.
    {func_info,{atom,guarded_row},{atom,pack},3}.
  {label,20}.
    {'%',{var_info,{x,0},[{type,{t_atom,[f,none]}}]}}.
    {'%',{var_info,{x,1},[{type,{t_cons,{t_integer,{99,116}},nil}}]}}.
    {'%',{var_info,{x,2},[{type,{t_cons,{t_tuple,3,true,#{}},nil}}]}}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    return.


{function, forward, 6, 22}.
  {label,21}.
    {line,[{location,"artifacts/beam-local/part-2420/next-probe/guarded_row.erl",
                     21}]}.
    {func_info,{atom,guarded_row},{atom,forward},6}.
  {label,22}.
    {'%',{var_info,{x,0},[{type,{t_tuple,4,true,#{1 => {t_atom,[row]}}}}]}}.
    {'%',{var_info,{x,2},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[cfg]},
                                     3 => {t_atom,[brief,long]}}}}]}}.
    {test_heap,7,6}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2},{x,3},{x,4},{x,5}]}}.
    return.


{function, module_info, 0, 24}.
  {label,23}.
    {line,[]}.
    {func_info,{atom,guarded_row},{atom,module_info},0}.
  {label,24}.
    {move,{atom,guarded_row},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 26}.
  {label,25}.
    {line,[]}.
    {func_info,{atom,guarded_row},{atom,module_info},1}.
  {label,26}.
    {move,{x,0},{x,1}}.
    {move,{atom,guarded_row},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
