{module, retry_rows}.  %% version = 0

{exports, [{class,1},{module_info,0},{module_info,1},{scan,2},{step,1}]}.

{attributes, []}.

{labels, 31}.


{function, scan, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2382/next-probe/retry_rows.erl",
                     3}]}.
    {func_info,{atom,retry_rows},{atom,scan},2}.
  {label,2}.
    {test,is_nonempty_list,{f,8},[{x,0}]}.
    {allocate,3,2}.
    {move,{x,1},{y,2}}.
    {get_list,{x,0},{y,1},{y,0}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2382/next-probe/retry_rows.erl",
                     4}]}.
    {call,1,{f,10}}. % select/1
    {'%',{var_info,{x,0},[{type,{t_atom,[batch,miss,single]}}]}}.
    {select_val,{tr,{x,0},{t_atom,[batch,miss,single]}},
                {f,5},
                {list,[{atom,miss},{f,4},{atom,single},{f,3}]}}.
  {label,3}.
    {move,{y,1},{x,0}}.
    {init_yregs,{list,[{y,1},{y,2}]}}.
    {line,[{location,"artifacts/beam-local/part-2382/next-probe/retry_rows.erl",
                     12}]}.
    {call,1,{f,18}}. % one/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,
                     {t_atom,[done]},
                     none,none,
                     [{{2,{t_atom,[fail]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[fail]},2 => {t_atom,[wrong]}}}}],
                     none,none}}]}}.
    {test,is_ne_exact,
          {f,6},
          [{tr,{x,0},
               {t_union,{t_atom,[done]},
                        none,none,
                        [{{2,{t_atom,[fail]}},
                          {t_tuple,2,true,
                                   #{1 => {t_atom,[fail]},
                                     2 => {t_atom,[wrong]}}}}],
                        none,none}},
           {atom,done}]}.
    {move,{literal,{fail,wrong}},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,2},3}. % scan/2
  {label,4}.
    {move,{y,2},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,2},3}. % scan/2
  {label,5}.
    {move,{y,1},{x,0}}.
    {init_yregs,{list,[{y,1},{y,2}]}}.
    {line,[{location,"artifacts/beam-local/part-2382/next-probe/retry_rows.erl",
                     7}]}.
    {call,1,{f,16}}. % many/1
    {test,is_eq_exact,{f,7},[{x,0},{atom,done}]}.
  {label,6}.
    {deallocate,3}.
    return.
  {label,7}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,2},3}. % scan/2
  {label,8}.
    {test,is_nil,{f,1},[{x,0}]}.
    {move,{x,1},{x,0}}.
    return.


{function, select, 1, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2382/next-probe/retry_rows.erl",
                     18}]}.
    {func_info,{atom,retry_rows},{atom,select},1}.
  {label,10}.
    {allocate,0,1}.
    {line,[{location,"artifacts/beam-local/part-2382/next-probe/retry_rows.erl",
                     19}]}.
    {call_ext,1,{extfunc,retry_rows,class,1}}.
    {select_val,{x,0},
                {f,14},
                {list,[{atom,a},{f,13},{atom,b},{f,12},{atom,none},{f,11}]}}.
  {label,11}.
    {move,{atom,miss},{x,0}}.
    {deallocate,0}.
    return.
  {label,12}.
    {move,{atom,single},{x,0}}.
    {deallocate,0}.
    return.
  {label,13}.
    {move,{atom,batch},{x,0}}.
    {deallocate,0}.
    return.
  {label,14}.
    {case_end,{x,0}}.


{function, many, 1, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2382/next-probe/retry_rows.erl",
                     24}]}.
    {func_info,{atom,retry_rows},{atom,many},1}.
  {label,16}.
    {call_ext_only,1,{extfunc,retry_rows,step,1}}.


{function, one, 1, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2382/next-probe/retry_rows.erl",
                     25}]}.
    {func_info,{atom,retry_rows},{atom,one},1}.
  {label,18}.
    {allocate,1,1}.
    {'try',{y,0},{f,19}}.
    {line,[{location,"artifacts/beam-local/part-2382/next-probe/retry_rows.erl",
                     27}]}.
    {call_ext,1,{extfunc,retry_rows,step,1}}.
    {test,is_tagged_tuple,{f,21},[{x,0},2,{atom,ok}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2382/next-probe/retry_rows.erl",
                     28}]}.
    {call_ext,1,{extfunc,retry_rows,step,1}}.
    {test,is_eq_exact,{f,20},[{x,0},{atom,done}]}.
    {try_end,{y,0}}.
    {move,{atom,done},{x,0}}.
    {deallocate,1}.
    return.
  {label,19}.
    {try_case,{y,0}}.
    {move,{literal,{fail,wrong}},{x,0}}.
    {deallocate,1}.
    return.
  {label,20}.
    {line,[{scope,[2]},
           {location,"artifacts/beam-local/part-2382/next-probe/retry_rows.erl",
                     28}]}.
    {badmatch,{x,0}}.
  {label,21}.
    {line,[{scope,[2]},
           {location,"artifacts/beam-local/part-2382/next-probe/retry_rows.erl",
                     27}]}.
    {badmatch,{x,0}}.


{function, class, 1, 23}.
  {label,22}.
    {line,[{location,"artifacts/beam-local/part-2382/next-probe/retry_rows.erl",
                     31}]}.
    {func_info,{atom,retry_rows},{atom,class},1}.
  {label,23}.
    {test,is_tuple,{f,22},[{x,0}]}.
    {test,test_arity,{f,22},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,0}}.
    return.


{function, step, 1, 25}.
  {label,24}.
    {line,[{location,"artifacts/beam-local/part-2382/next-probe/retry_rows.erl",
                     32}]}.
    {func_info,{atom,retry_rows},{atom,step},1}.
  {label,25}.
    {test,is_tuple,{f,26},[{x,0}]}.
    {test,test_arity,{f,26},[{x,0},2]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    return.
  {label,26}.
    return.


{function, module_info, 0, 28}.
  {label,27}.
    {line,[]}.
    {func_info,{atom,retry_rows},{atom,module_info},0}.
  {label,28}.
    {move,{atom,retry_rows},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 30}.
  {label,29}.
    {line,[]}.
    {func_info,{atom,retry_rows},{atom,module_info},1}.
  {label,30}.
    {move,{x,0},{x,1}}.
    {move,{atom,retry_rows},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
