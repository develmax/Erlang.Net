{module, column_tails}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,1}]}.

{attributes, []}.

{labels, 21}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2459/next-probe/column_tails.erl",
                     3}]}.
    {func_info,{atom,column_tails},{atom,run},1}.
  {label,2}.
    {test,is_tuple,{f,1},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,1},
                        {list,[3,{f,9},4,{f,4},5,{f,3}]}}.
  {label,3}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,1},[{x,1},{atom,wide}]}.
    {jump,{f,10}}.
  {label,4}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},2,{x,2}}.
    {select_val,{x,1},{f,1},{list,[{atom,key},{f,6},{atom,step},{f,5}]}}.
  {label,5}.
    {move,{x,2},{x,0}}.
    {call_only,1,{f,2}}. % run/1
  {label,6}.
    {get_tuple_element,{x,0},3,{x,1}}.
    {test,is_nil,{f,7},[{x,2}]}.
    {move,{x,1},{x,0}}.
    {call_only,1,{f,12}}. % out/1
  {label,7}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_nil,{f,8},[{x,0}]}.
    {move,{x,2},{x,0}}.
    {call_only,2,{f,14}}. % out/2
  {label,8}.
    {swap,{x,1},{x,2}}.
    {call_only,3,{f,16}}. % out/3
  {label,9}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,1},[{x,1},{atom,narrow}]}.
  {label,10}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {call_only,1,{f,2}}. % run/1


{function, out, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2459/next-probe/column_tails.erl",
                     9}]}.
    {func_info,{atom,column_tails},{atom,out},1}.
  {label,12}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,one},{x,0}]}}.
    return.


{function, out, 2, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2459/next-probe/column_tails.erl",
                     10}]}.
    {func_info,{atom,column_tails},{atom,out},2}.
  {label,14}.
    {'%',{var_info,{x,0},
                   [{type,{t_union,{t_atom,any},
                                   {t_cons,any,any},
                                   {t_number,any},
                                   {t_tuple,0,false,#{}},
                                   {t_record,nil,#{}},
                                   other}}]}}.
    {test_heap,4,2}.
    {put_tuple2,{x,0},{list,[{atom,two},{x,0},{x,1}]}}.
    return.


{function, out, 3, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2459/next-probe/column_tails.erl",
                     11}]}.
    {func_info,{atom,column_tails},{atom,out},3}.
  {label,16}.
    {'%',{var_info,{x,0},
                   [{type,{t_union,{t_atom,any},
                                   {t_cons,any,any},
                                   {t_number,any},
                                   {t_tuple,0,false,#{}},
                                   {t_record,nil,#{}},
                                   other}}]}}.
    {'%',{var_info,{x,1},
                   [{type,{t_union,{t_atom,any},
                                   {t_cons,any,any},
                                   {t_number,any},
                                   {t_tuple,0,false,#{}},
                                   {t_record,nil,#{}},
                                   other}}]}}.
    {test_heap,5,3}.
    {put_tuple2,{x,0},{list,[{atom,three},{x,0},{x,1},{x,2}]}}.
    return.


{function, module_info, 0, 18}.
  {label,17}.
    {line,[]}.
    {func_info,{atom,column_tails},{atom,module_info},0}.
  {label,18}.
    {move,{atom,column_tails},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 20}.
  {label,19}.
    {line,[]}.
    {func_info,{atom,column_tails},{atom,module_info},1}.
  {label,20}.
    {move,{x,0},{x,1}}.
    {move,{atom,column_tails},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
