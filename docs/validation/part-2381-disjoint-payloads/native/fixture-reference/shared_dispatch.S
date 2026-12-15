{module, shared_dispatch}.  %% version = 0

{exports, [{check,1},
           {choose,0},
           {classify,1},
           {module_info,0},
           {module_info,1},
           {read,0},
           {value,1}]}.

{attributes, []}.

{labels, 36}.


{function, classify, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2380/dispatch-probe/shared_dispatch.erl",
                     4}]}.
    {func_info,{atom,shared_dispatch},{atom,classify},1}.
  {label,2}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2380/dispatch-probe/shared_dispatch.erl",
                     5}]}.
    {call_ext,1,{extfunc,shared_dispatch,value,1}}.
    {test,is_tuple,{f,10},[{x,0}]}.
    {test,test_arity,{f,10},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {select_val,{x,1},{f,10},{list,[{atom,absent},{f,8},{atom,found},{f,3}]}}.
  {label,3}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {test,is_tagged_tuple,{f,10},[{x,1},4,{atom,item}]}.
    {get_tuple_element,{x,1},2,{x,0}}.
    {select_val,{x,0},{f,5},{list,[{atom,first},{f,4},{atom,second},{f,7}]}}.
  {label,4}.
    {deallocate,1}.
    return.
  {label,5}.
    {move,{y,0},{x,0}}.
    {init_yregs,{list,[{y,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2380/dispatch-probe/shared_dispatch.erl",
                     9}]}.
    {call_ext,1,{extfunc,shared_dispatch,check,1}}.
    {select_val,{x,0},{f,9},{list,[{atom,false},{f,7},{atom,true},{f,6}]}}.
  {label,6}.
    {move,{atom,first},{x,0}}.
    {deallocate,1}.
    return.
  {label,7}.
    {move,{atom,alternate},{x,0}}.
    {deallocate,1}.
    return.
  {label,8}.
    {move,{atom,missing},{x,0}}.
    {deallocate,1}.
    return.
  {label,9}.
    {case_end,{x,0}}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2380/dispatch-probe/shared_dispatch.erl",
                     5}]}.
    {case_end,{x,0}}.


{function, value, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2380/dispatch-probe/shared_dispatch.erl",
                     15}]}.
    {func_info,{atom,shared_dispatch},{atom,value},1}.
  {label,12}.
    {test,is_tagged_tuple,{f,11},[{x,0},3,{atom,packet}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    return.


{function, check, 1, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2380/dispatch-probe/shared_dispatch.erl",
                     16}]}.
    {func_info,{atom,shared_dispatch},{atom,check},1}.
  {label,14}.
    {test,is_tagged_tuple,{f,13},[{x,0},3,{atom,packet}]}.
    {get_tuple_element,{x,0},2,{x,0}}.
    return.


{function, choose, 0, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2380/dispatch-probe/shared_dispatch.erl",
                     17}]}.
    {func_info,{atom,shared_dispatch},{atom,choose},0}.
  {label,16}.
    {allocate,0,0}.
    {line,[{location,"artifacts/beam-local/part-2380/dispatch-probe/shared_dispatch.erl",
                     19}]}.
    {call_ext,0,{extfunc,shared_dispatch,read,0}}.
    {test,is_tuple,{f,23},[{x,0}]}.
    {test,test_arity,{f,23},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {select_val,{x,1},{f,23},{list,[{atom,group},{f,18},{atom,other},{f,17}]}}.
  {label,17}.
    {call_last,0,{f,27},0}. % b/0
  {label,18}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {select_val,{x,1},
                {f,23},
                {list,[{atom,alpha},
                       {f,22},
                       {atom,beta},
                       {f,21},
                       {atom,fourth},
                       {f,20},
                       {atom,gamma},
                       {f,19}]}}.
  {label,19}.
    {line,[{location,"artifacts/beam-local/part-2380/dispatch-probe/shared_dispatch.erl",
                     22}]}.
    {call,0,{f,27}}. % b/0
    {'%',{var_info,{x,0},[{type,{t_atom,[bb]}}]}}.
    {move,{literal,{problem,empty}},{x,1}}.
    {call_last,2,{f,29},0}. % use/2
  {label,20}.
    {call_last,0,{f,25},0}. % a/0
  {label,21}.
    {line,[{location,"artifacts/beam-local/part-2380/dispatch-probe/shared_dispatch.erl",
                     21}]}.
    {call,0,{f,27}}. % b/0
    {'%',{var_info,{x,0},[{type,{t_atom,[bb]}}]}}.
    {move,{literal,{problem,empty}},{x,1}}.
    {call_last,2,{f,29},0}. % use/2
  {label,22}.
    {line,[{location,"artifacts/beam-local/part-2380/dispatch-probe/shared_dispatch.erl",
                     20}]}.
    {call,0,{f,25}}. % a/0
    {'%',{var_info,{x,0},[{type,{t_atom,[aa]}}]}}.
    {move,{literal,{problem,empty}},{x,1}}.
    {call_last,2,{f,29},0}. % use/2
  {label,23}.
    {test_heap,6,1}.
    {put_tuple2,{x,0},{list,[{atom,unknown},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,problem},{x,0}]}}.
    {deallocate,0}.
    return.


{function, a, 0, 25}.
  {label,24}.
    {line,[{location,"artifacts/beam-local/part-2380/dispatch-probe/shared_dispatch.erl",
                     27}]}.
    {func_info,{atom,shared_dispatch},{atom,a},0}.
  {label,25}.
    {move,{atom,aa},{x,0}}.
    return.


{function, b, 0, 27}.
  {label,26}.
    {line,[{location,"artifacts/beam-local/part-2380/dispatch-probe/shared_dispatch.erl",
                     28}]}.
    {func_info,{atom,shared_dispatch},{atom,b},0}.
  {label,27}.
    {move,{atom,bb},{x,0}}.
    return.


{function, use, 2, 29}.
  {label,28}.
    {line,[{location,"artifacts/beam-local/part-2380/dispatch-probe/shared_dispatch.erl",
                     29}]}.
    {func_info,{atom,shared_dispatch},{atom,use},2}.
  {label,29}.
    {'%',{var_info,{x,0},[{type,{t_atom,[aa,bb]}}]}}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_atom,[problem]},
                                     2 => {t_atom,[empty]}}}}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{x,0},{literal,{problem,empty}}]}}.
    return.


{function, read, 0, 31}.
  {label,30}.
    {line,[{location,"artifacts/beam-local/part-2380/dispatch-probe/shared_dispatch.erl",
                     30}]}.
    {func_info,{atom,shared_dispatch},{atom,read},0}.
  {label,31}.
    {bif,get,{f,0},[{atom,choice}],{x,0}}.
    return.


{function, module_info, 0, 33}.
  {label,32}.
    {line,[]}.
    {func_info,{atom,shared_dispatch},{atom,module_info},0}.
  {label,33}.
    {move,{atom,shared_dispatch},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 35}.
  {label,34}.
    {line,[]}.
    {func_info,{atom,shared_dispatch},{atom,module_info},1}.
  {label,35}.
    {move,{x,0},{x,1}}.
    {move,{atom,shared_dispatch},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
