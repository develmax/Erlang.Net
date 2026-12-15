{module, field_order}.  %% version = 0

{exports, [{both,2},
           {checked,2},
           {known,2},
           {mixed,2},
           {module_info,0},
           {module_info,1},
           {reverse,2},
           {run,2},
           {trip,3}]}.

{attributes, []}.

{labels, 33}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2339/field_order.erl",4}]}.
    {func_info,{atom,field_order},{atom,run},2}.
  {label,2}.
    {test_heap,4,2}.
    {put_tuple2,{x,1},{list,[{atom,cell},{x,1},{atom,undefined}]}}.
    {call_only,2,{f,4}}. % pair/2


{function, pair, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2339/field_order.erl",5}]}.
    {func_info,{atom,field_order},{atom,pair},2}.
  {label,4}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[cell]},
                                     3 => {t_atom,[undefined]}}}}]}}.
    {test,is_tagged_tuple,{f,3},[{x,0},3,{atom,cell}]}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {call_only,2,{f,26}}. % combine/2


{function, known, 2, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2339/field_order.erl",6}]}.
    {func_info,{atom,field_order},{atom,known},2}.
  {label,6}.
    {test_heap,4,2}.
    {put_tuple2,{x,0},{list,[{atom,cell},{x,0},{atom,undefined}]}}.
    {call_only,2,{f,8}}. % other/2


{function, other, 2, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2339/field_order.erl",7}]}.
    {func_info,{atom,field_order},{atom,other},2}.
  {label,8}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[cell]},
                                     3 => {t_atom,[undefined]}}}}]}}.
    {test,is_tagged_tuple,{f,7},[{x,1},3,{atom,cell}]}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {call_only,2,{f,26}}. % combine/2


{function, checked, 2, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2339/field_order.erl",8}]}.
    {func_info,{atom,field_order},{atom,checked},2}.
  {label,10}.
    {test,is_tagged_tuple,{f,9},[{x,0},3,{atom,cell}]}.
    {test,is_tagged_tuple,{f,9},[{x,1},3,{atom,cell}]}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {call_only,2,{f,26}}. % combine/2


{function, both, 2, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2339/field_order.erl",9}]}.
    {func_info,{atom,field_order},{atom,both},2}.
  {label,12}.
    {test_heap,8,2}.
    {put_tuple2,{x,0},{list,[{atom,cell},{x,0},{atom,undefined}]}}.
    {put_tuple2,{x,1},{list,[{atom,cell},{x,1},{atom,undefined}]}}.
    {call_only,2,{f,14}}. % proven/2


{function, proven, 2, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2339/field_order.erl",10}]}.
    {func_info,{atom,field_order},{atom,proven},2}.
  {label,14}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[cell]},
                                     3 => {t_atom,[undefined]}}}}]}}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[cell]},
                                     3 => {t_atom,[undefined]}}}}]}}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {call_only,2,{f,26}}. % combine/2


{function, reverse, 2, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2339/field_order.erl",11}]}.
    {func_info,{atom,field_order},{atom,reverse},2}.
  {label,16}.
    {test,is_tagged_tuple,{f,15},[{x,0},3,{atom,cell}]}.
    {test,is_tagged_tuple,{f,15},[{x,1},3,{atom,cell}]}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {swap,{x,0},{x,1}}.
    {call_only,2,{f,26}}. % combine/2


{function, mixed, 2, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2339/field_order.erl",12}]}.
    {func_info,{atom,field_order},{atom,mixed},2}.
  {label,18}.
    {test_heap,4,2}.
    {put_tuple2,{x,1},{list,[{atom,cell},{atom,undefined},{x,1}]}}.
    {call_only,2,{f,20}}. % distinct/2


{function, distinct, 2, 20}.
  {label,19}.
    {line,[{location,"artifacts/beam-local/part-2339/field_order.erl",13}]}.
    {func_info,{atom,field_order},{atom,distinct},2}.
  {label,20}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[cell]},
                                     2 => {t_atom,[undefined]}}}}]}}.
    {test,is_tagged_tuple,{f,19},[{x,0},3,{atom,cell}]}.
    {get_tuple_element,{x,1},2,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {call_only,2,{f,26}}. % combine/2


{function, trip, 3, 22}.
  {label,21}.
    {line,[{location,"artifacts/beam-local/part-2339/field_order.erl",14}]}.
    {func_info,{atom,field_order},{atom,trip},3}.
  {label,22}.
    {test_heap,4,3}.
    {put_tuple2,{x,1},{list,[{atom,cell},{x,1},{atom,undefined}]}}.
    {call_only,3,{f,24}}. % three/3


{function, three, 3, 24}.
  {label,23}.
    {line,[{location,"artifacts/beam-local/part-2339/field_order.erl",15}]}.
    {func_info,{atom,field_order},{atom,three},3}.
  {label,24}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[cell]},
                                     3 => {t_atom,[undefined]}}}}]}}.
    {test,is_tagged_tuple,{f,23},[{x,0},3,{atom,cell}]}.
    {test,is_tagged_tuple,{f,23},[{x,2},3,{atom,cell}]}.
    {get_tuple_element,{x,2},1,{x,2}}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {call_only,3,{f,28}}. % combine3/3


{function, combine, 2, 26}.
  {label,25}.
    {line,[{location,"artifacts/beam-local/part-2339/field_order.erl",16}]}.
    {func_info,{atom,field_order},{atom,combine},2}.
  {label,26}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, combine3, 3, 28}.
  {label,27}.
    {line,[{location,"artifacts/beam-local/part-2339/field_order.erl",17}]}.
    {func_info,{atom,field_order},{atom,combine3},3}.
  {label,28}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    return.


{function, module_info, 0, 30}.
  {label,29}.
    {line,[]}.
    {func_info,{atom,field_order},{atom,module_info},0}.
  {label,30}.
    {move,{atom,field_order},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 32}.
  {label,31}.
    {line,[]}.
    {func_info,{atom,field_order},{atom,module_info},1}.
  {label,32}.
    {move,{x,0},{x,1}}.
    {move,{atom,field_order},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
