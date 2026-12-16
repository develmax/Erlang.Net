{module, setup_delivery}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,3}]}.

{attributes, []}.

{labels, 23}.


{function, run, 3, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2438/next-probe/setup_delivery.erl",
                     5}]}.
    {func_info,{atom,setup_delivery},{atom,run},3}.
  {label,2}.
    {allocate_heap,6,3,3}.
    {init_yregs,{list,[{y,0},{y,1},{y,2}]}}.
    {move,{x,2},{y,3}}.
    {move,{x,1},{y,4}}.
    {move,{x,0},{y,5}}.
    {bif,self,{f,0},[],{x,0}}.
    {put_tuple2,{x,1},{list,[{atom,ready},{x,0}]}}.
    {move,{y,5},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2438/next-probe/setup_delivery.erl",
                     6}]}.
    {call,2,{f,10}}. % tell/2
    {move,{atom,true},{x,1}}.
    {move,{atom,trap_exit},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2438/next-probe/setup_delivery.erl",
                     7}]}.
    {call_ext,2,{extfunc,erlang,process_flag,2}}.
    {call_ext,0,{extfunc,erlang,group_leader,0}}.
    {move,{x,0},{y,2}}.
    {move,{atom,init},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2438/next-probe/setup_delivery.erl",
                     8}]}.
    {call_ext,1,{extfunc,erlang,whereis,1}}.
    {test,is_eq,{f,3},[{y,2},{x,0}]}.
    {move,{atom,init},{y,2}}.
    {jump,{f,4}}.
  {label,3}.
    {init_yregs,{list,[{y,2}]}}.
    {call_ext,0,{extfunc,erlang,group_leader,0}}.
    {move,{x,0},{y,2}}.
  {label,4}.
    {bif,self,{f,0},[],{x,1}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2438/next-probe/setup_delivery.erl",
                     12}]}.
    {call,2,{f,12}}. % install/2
    {test,is_tagged_tuple,{f,8},[{y,4},3,{atom,cfg}]}.
    {test_heap,6,0}.
    {get_tuple_element,{y,4},1,{y,1}}.
    {bif,self,{f,0},[],{x,0}}.
    {put_tuple2,{x,1},{list,[{atom,mail},{y,1}]}}.
    {put_tuple2,{x,1},{list,[{x,1},{x,0}]}}.
    {move,{atom,key},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2438/next-probe/setup_delivery.erl",
                     14}]}.
    {call,2,{f,12}}. % install/2
    {test_heap,5,0}.
    {put_tuple2,{y,2},{list,[{atom,s},{atom,undefined},{y,4},{y,2}]}}.
    {move,{y,3},{x,1}}.
    {init_yregs,{list,[{y,3}]}}.
    {move,{y,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2438/next-probe/setup_delivery.erl",
                     16}]}.
    {call,2,{f,14}}. % start/2
    {move,{x,0},{y,3}}.
    {test,is_tuple,{f,7},[{x,0}]}.
    {test,test_arity,{f,7},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,0}}.
    {get_tuple_element,{y,3},1,{y,0}}.
    {select_val,{x,0},{f,7},{list,[{atom,error},{f,6},{atom,ok},{f,5}]}}.
  {label,5}.
    {get_tuple_element,{y,4},2,{x,0}}.
    {move,{y,0},{y,4}}.
    {move,{y,1},{y,3}}.
    {trim,2,4}.
    {line,[{location,"artifacts/beam-local/part-2438/next-probe/setup_delivery.erl",
                     18}]}.
    {call,1,{f,16}}. % check/1
    {'%',{var_info,{x,0},[{type,{t_atom,[ok]}}]}}.
    {test_heap,7,0}.
    {bif,self,{f,0},[],{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    {put_tuple2,{x,1},{list,[{atom,started},{y,1},{x,0}]}}.
    {move,{y,0},{y,1}}.
    {trim,1,3}.
    {move,{y,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2438/next-probe/setup_delivery.erl",
                     19}]}.
    {call,2,{f,10}}. % tell/2
    {test_heap,5,0}.
    {update_record,
        {atom,reuse},
        4,
        {tr,{y,0},
            {t_tuple,4,true,
                #{1 => {t_atom,[s]},
                  2 => {t_atom,[undefined]},
                  3 => {t_tuple,3,true,#{1 => {t_atom,[cfg]}}}}}},
        {x,1},
        {list,[2,{y,1}]}}.
    {move,{y,2},{x,0}}.
    {call_last,2,{f,18},3}. % loop/2
  {label,6}.
    {test_heap,4,0}.
    {put_tuple2,{x,1},{list,[{atom,started},{y,1},{y,3}]}}.
    {move,{y,5},{x,0}}.
    {move,{y,0},{y,5}}.
    {trim,5,1}.
    {line,[{location,"artifacts/beam-local/part-2438/next-probe/setup_delivery.erl",
                     22}]}.
    {call,2,{f,10}}. % tell/2
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2438/next-probe/setup_delivery.erl",
                     23}]}.
    {call_ext_last,1,{extfunc,erlang,exit,1},1}.
  {label,7}.
    {test_heap,7,0}.
    {put_tuple2,{x,0},{list,[{atom,error},{y,3}]}}.
    {put_tuple2,{x,1},{list,[{atom,started},{y,1},{x,0}]}}.
    {move,{y,5},{x,0}}.
    {move,{y,3},{y,5}}.
    {trim,5,1}.
    {line,[{location,"artifacts/beam-local/part-2438/next-probe/setup_delivery.erl",
                     25}]}.
    {call,2,{f,10}}. % tell/2
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2438/next-probe/setup_delivery.erl",
                     26}]}.
    {call_ext_last,1,{extfunc,erlang,exit,1},1}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2438/next-probe/setup_delivery.erl",
                     13}]}.
    {badrecord,{y,4}}.


{function, tell, 2, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2438/next-probe/setup_delivery.erl",
                     28}]}.
    {func_info,{atom,setup_delivery},{atom,tell},2}.
  {label,10}.
    {'%',
     {var_info,
      {x,1},
      [{type,
        {t_union,none,none,none,
         [{{2,{t_atom,[ready]}},
           {t_tuple,2,true,#{1 => {t_atom,[ready]},2 => pid}}},
          {{3,{t_atom,[started]}},
           {t_tuple,3,true,
            #{1 => {t_atom,[started]},
              3 =>
               {t_union,none,none,none,
                [{{2,{t_atom,[error]}},
                  {t_tuple,2,true,#{1 => {t_atom,[error]}}}},
                 {{2,{t_atom,[ok]}},
                  {t_tuple,2,true,#{1 => {t_atom,[ok]},2 => pid}}}],
                none,none}}}}],
         none,none}}]}}.
    {allocate,0,2}.
    send.
    {deallocate,0}.
    return.


{function, install, 2, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2438/next-probe/setup_delivery.erl",
                     29}]}.
    {func_info,{atom,setup_delivery},{atom,install},2}.
  {label,12}.
    {'%',{var_info,{x,0},
                   [{type,{t_union,{t_atom,[key]},none,none,none,none,pid}}]}}.
    {'%',
        {var_info,
            {x,1},
            [{type,
                 {t_union,none,none,none,
                     {t_tuple,2,true,
                         #{1 => {t_tuple,2,true,#{1 => {t_atom,[mail]}}},
                           2 => pid}},
                     none,pid}}]}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, start, 2, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2438/next-probe/setup_delivery.erl",
                     30}]}.
    {func_info,{atom,setup_delivery},{atom,start},2}.
  {label,14}.
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,4,true,
                     #{1 => {t_atom,[s]},
                       2 => {t_atom,[undefined]},
                       3 => {t_tuple,3,true,#{1 => {t_atom,[cfg]}}}}}}]}}.
    {move,{x,1},{x,0}}.
    return.


{function, check, 1, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2438/next-probe/setup_delivery.erl",
                     31}]}.
    {func_info,{atom,setup_delivery},{atom,check},1}.
  {label,16}.
    {move,{atom,ok},{x,0}}.
    return.


{function, loop, 2, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2438/next-probe/setup_delivery.erl",
                     32}]}.
    {func_info,{atom,setup_delivery},{atom,loop},2}.
  {label,18}.
    {'%',
        {var_info,
            {x,1},
            [{type,
                 {t_tuple,4,true,
                     #{1 => {t_atom,[s]},
                       3 => {t_tuple,3,true,#{1 => {t_atom,[cfg]}}}}}}]}}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, module_info, 0, 20}.
  {label,19}.
    {line,[]}.
    {func_info,{atom,setup_delivery},{atom,module_info},0}.
  {label,20}.
    {move,{atom,setup_delivery},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 22}.
  {label,21}.
    {line,[]}.
    {func_info,{atom,setup_delivery},{atom,module_info},1}.
  {label,22}.
    {move,{x,0},{x,1}}.
    {move,{atom,setup_delivery},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
