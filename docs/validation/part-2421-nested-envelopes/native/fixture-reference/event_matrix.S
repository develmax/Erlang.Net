{module, event_matrix}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,2}]}.

{attributes, []}.

{labels, 23}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2421/next-probe/event_matrix.erl",
                     4}]}.
    {func_info,{atom,event_matrix},{atom,run},2}.
  {label,2}.
    {test,is_tuple,{f,8},[{x,0}]}.
    {test,test_arity,{f,8},[{x,0},3]}.
    {get_tuple_element,{x,0},0,{x,2}}.
    {get_tuple_element,{x,0},2,{x,3}}.
    {test,is_eq_exact,{f,3},[{x,2},{atom,note}]}.
    {test,is_tuple,{f,3},[{x,3}]}.
    {test,test_arity,{f,3},[{x,3},3]}.
    {get_tuple_element,{x,3},1,{x,4}}.
    {test,is_eq_exact,{f,3},[{x,4},{atom,change}]}.
    {get_tuple_element,{x,3},2,{x,4}}.
    {test,is_tuple,{f,3},[{x,4}]}.
    {test,test_arity,{f,3},[{x,4},2]}.
    {get_tuple_element,{x,4},0,{x,5}}.
    {bif,node,{f,3},[{x,5}],{x,6}}.
    {bif,node,{f,0},[],{x,7}}.
    {test,is_eq_exact,{f,3},[{tr,{x,6},{t_atom,any}},{tr,{x,7},{t_atom,any}}]}.
    {allocate,2,6}.
    {move,{x,5},{y,0}}.
    {move,{x,3},{y,1}}.
    {get_tuple_element,{x,4},1,{x,0}}.
    {move,{x,1},{x,2}}.
    {move,{x,0},{x,1}}.
    {move,{x,5},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2421/next-probe/event_matrix.erl",
                     5}]}.
    {call,3,{f,18}}. % apply_change/3
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,4,true,
                                   #{1 => {t_atom,[changed]},
                                     2 => identifier}}}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,1},{list,[{atom,changed},{y,0}]}}.
    {get_tuple_element,{y,1},0,{x,2}}.
    {move,{x,0},{y,1}}.
    {trim,1,1}.
    {move,{x,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2421/next-probe/event_matrix.erl",
                     6}]}.
    send.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,3}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {bif,node,{f,4},[{x,0}],{x,4}}.
    {bif,node,{f,0},[],{x,5}}.
    {test,is_eq_exact,{f,8},[{tr,{x,4},{t_atom,any}},{tr,{x,5},{t_atom,any}}]}.
  {label,4}.
    {test,is_tuple,{f,8},[{x,3}]}.
    {test,test_arity,{f,7},[{x,3},3]}.
    {get_tuple_element,{x,3},1,{x,4}}.
    {test,is_tuple,{f,7},[{x,4}]}.
    {get_tuple_element,{x,3},0,{x,5}}.
    {get_tuple_element,{x,3},2,{x,6}}.
    {select_tuple_arity,{tr,{x,4},{t_tuple,0,false,#{}}},
                        {f,7},
                        {list,[4,{f,6},6,{f,5}]}}.
  {label,5}.
    {get_tuple_element,{x,4},0,{x,7}}.
    {test,is_eq_exact,{f,7},[{x,7},{atom,ctx}]}.
    {allocate,5,7}.
    {move,{x,5},{y,0}}.
    {move,{x,4},{y,1}}.
    {move,{x,6},{y,2}}.
    {move,{x,0},{y,3}}.
    {move,{x,1},{y,4}}.
    {line,[{location,"artifacts/beam-local/part-2421/next-probe/event_matrix.erl",
                     15}]}.
    {call,0,{f,10}}. % stamp/0
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{y,1}}.
    {trim,1,4}.
    {move,{x,2},{x,0}}.
    {call,2,{f,12}}. % prepare/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{2 => {t_tuple,6,true,#{1 => {t_atom,[ctx]}}}}}}]}}.
    {move,{y,1},{x,2}}.
    {move,{y,2},{x,3}}.
    {move,{x,0},{x,1}}.
    {move,{y,3},{x,4}}.
    {move,{y,0},{x,0}}.
    {trim,3,1}.
    {call,5,{f,14}}. % emit/5
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{atom,done},{y,0}]}}.
    {deallocate,1}.
    return.
  {label,6}.
    {get_tuple_element,{x,4},0,{x,7}}.
    {test,is_eq_exact,{f,7},[{x,7},{atom,binding}]}.
    {allocate_heap,4,7,7}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,6},{y,1}}.
    {move,{x,0},{y,2}}.
    {move,{x,1},{y,3}}.
    {get_tuple_element,{x,4},1,{x,0}}.
    {get_tuple_element,{x,4},2,{x,1}}.
    {get_tuple_element,{x,4},3,{x,2}}.
    {put_tuple2,{x,1},
                {list,[{atom,ctx},
                       {atom,true},
                       {x,2},
                       {atom,undefined},
                       {x,1},
                       {x,0}]}}.
    {move,{x,5},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2421/next-probe/event_matrix.erl",
                     11}]}.
    {call,2,{f,12}}. % prepare/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{2 => {t_tuple,6,true,#{1 => {t_atom,[ctx]}}}}}}]}}.
    {move,{x,0},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2421/next-probe/event_matrix.erl",
                     12}]}.
    {call,0,{f,10}}. % stamp/0
    {move,{y,0},{x,1}}.
    {move,{y,1},{x,2}}.
    {move,{y,2},{x,3}}.
    {move,{y,3},{x,4}}.
    {trim,3,1}.
    {call,5,{f,14}}. % emit/5
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{atom,done},{y,0}]}}.
    {deallocate,1}.
    return.
  {label,7}.
    {test,is_eq_exact,{f,8},[{x,2},{atom,fault}]}.
    {test,test_arity,{f,8},[{x,3},3]}.
    {get_tuple_element,{x,3},2,{x,2}}.
    {test,is_nonempty_list,{f,8},[{x,2}]}.
    {get_list,{x,2},{x,4},{x,2}}.
    {test,is_tagged_tuple,{f,8},[{x,4},2,{atom,binding}]}.
    {allocate,5,5}.
    {move,{x,4},{y,0}}.
    {move,{x,2},{y,1}}.
    {move,{x,0},{y,2}}.
    {move,{x,3},{y,3}}.
    {move,{x,1},{y,4}}.
    {line,[{location,"artifacts/beam-local/part-2421/next-probe/event_matrix.erl",
                     18}]}.
    {call,0,{f,10}}. % stamp/0
    {test_heap,7,1}.
    {get_tuple_element,{y,0},1,{x,1}}.
    {put_tuple2,{x,1},
                {list,[{atom,ctx},
                       {atom,true},
                       {x,1},
                       {atom,undefined},
                       {atom,undefined},
                       {atom,undefined}]}}.
    {get_tuple_element,{y,3},0,{x,2}}.
    {move,{x,0},{y,3}}.
    {trim,1,4}.
    {move,{x,2},{x,0}}.
    {call,2,{f,12}}. % prepare/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{2 => {t_tuple,6,true,#{1 => {t_atom,[ctx]}}}}}}]}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,3}}.
    {move,{x,0},{x,1}}.
    {move,{y,3},{x,4}}.
    {move,{y,2},{x,0}}.
    {trim,3,1}.
    {call,5,{f,16}}. % report/5
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{atom,done},{y,0}]}}.
    {deallocate,1}.
    return.
  {label,8}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{atom,done},{x,1}]}}.
    return.


{function, stamp, 0, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2421/next-probe/event_matrix.erl",
                     21}]}.
    {func_info,{atom,event_matrix},{atom,stamp},0}.
  {label,10}.
    {allocate,0,0}.
    {bif,self,{f,0},[],{x,0}}.
    {move,{atom,stamp},{x,1}}.
    send.
    {deallocate,0}.
    return.


{function, prepare, 2, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2421/next-probe/event_matrix.erl",
                     22}]}.
    {func_info,{atom,event_matrix},{atom,prepare},2}.
  {label,12}.
    {'%',{var_info,{x,1},[{type,{t_tuple,6,true,#{1 => {t_atom,[ctx]}}}}]}}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {bif,self,{f,0},[],{x,0}}.
    {move,{atom,prepared},{x,1}}.
    send.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{y,1},{y,0}]}}.
    {deallocate,2}.
    return.


{function, emit, 5, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2421/next-probe/event_matrix.erl",
                     23}]}.
    {func_info,{atom,event_matrix},{atom,emit},5}.
  {label,14}.
    {'%',
        {var_info,
            {x,1},
            [{type,
                 {t_tuple,2,true,
                     #{2 => {t_tuple,6,true,#{1 => {t_atom,[ctx]}}}}}}]}}.
    {allocate_heap,0,7,5}.
    {bif,self,{f,0},[],{x,5}}.
    {put_tuple2,{x,1},{list,[{atom,emitted},{x,0},{x,1},{x,2},{x,3},{x,4}]}}.
    {move,{x,5},{x,0}}.
    send.
    {deallocate,0}.
    return.


{function, report, 5, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2421/next-probe/event_matrix.erl",
                     24}]}.
    {func_info,{atom,event_matrix},{atom,report},5}.
  {label,16}.
    {'%',
        {var_info,
            {x,1},
            [{type,
                 {t_tuple,2,true,
                     #{2 => {t_tuple,6,true,#{1 => {t_atom,[ctx]}}}}}}]}}.
    {allocate_heap,0,7,5}.
    {bif,self,{f,0},[],{x,5}}.
    {put_tuple2,{x,1},{list,[{atom,reported},{x,0},{x,1},{x,2},{x,3},{x,4}]}}.
    {move,{x,5},{x,0}}.
    send.
    {deallocate,0}.
    return.


{function, apply_change, 3, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2421/next-probe/event_matrix.erl",
                     25}]}.
    {func_info,{atom,event_matrix},{atom,apply_change},3}.
  {label,18}.
    {'%',{var_info,{x,0},[{type,identifier}]}}.
    {test_heap,5,3}.
    {put_tuple2,{x,0},{list,[{atom,changed},{x,0},{x,1},{x,2}]}}.
    return.


{function, module_info, 0, 20}.
  {label,19}.
    {line,[]}.
    {func_info,{atom,event_matrix},{atom,module_info},0}.
  {label,20}.
    {move,{atom,event_matrix},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 22}.
  {label,21}.
    {line,[]}.
    {func_info,{atom,event_matrix},{atom,module_info},1}.
  {label,22}.
    {move,{x,0},{x,1}}.
    {move,{atom,event_matrix},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
