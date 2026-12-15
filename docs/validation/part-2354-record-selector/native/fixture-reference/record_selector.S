{module, record_selector}.  %% version = 0

{exports, [{lookup,2},{module_info,0},{module_info,1},{open,1},{run,2}]}.

{attributes, []}.

{labels, 26}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2354/record_selector.erl",4}]}.
    {func_info,{atom,record_selector},{atom,run},2}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,0},3,{atom,item}]}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {call,1,{f,4}}. % text/1
    {'%',{var_info,{x,0},[{type,{t_cons,{t_integer,{97,116}},nil}}]}}.
    {swap,{y,1},{x,0}}.
    {move,{y,0},{x,1}}.
    {trim,1,1}.
    {call,2,{f,15}}. % find/2
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{y,0},{x,0}]}}.
    {deallocate,1}.
    return.


{function, text, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2354/record_selector.erl",5}]}.
    {func_info,{atom,record_selector},{atom,text},1}.
  {label,4}.
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{1 => {t_atom,[item]}}}}]}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {select_val,{x,0},
                {f,8},
                {list,[{atom,a},
                       {f,7},
                       {atom,b},
                       {f,6},
                       {atom,c},
                       {f,5},
                       {atom,z},
                       {f,7}]}}.
  {label,5}.
    {move,{literal,"right"},{x,0}}.
    return.
  {label,6}.
    {move,{literal,"left"},{x,0}}.
    return.
  {label,7}.
    {move,{literal,"same"},{x,0}}.
    return.
  {label,8}.
    {move,{literal,"other"},{x,0}}.
    return.


{function, open, 1, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2354/record_selector.erl",
                     10}]}.
    {func_info,{atom,record_selector},{atom,open},1}.
  {label,10}.
    {test,is_tagged_tuple,{f,13},[{x,0},3,{atom,item}]}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {select_val,{x,0},
                {f,13},
                {list,[{atom,a},{f,12},{atom,b},{f,11},{atom,z},{f,12}]}}.
  {label,11}.
    {move,{literal,"left"},{x,0}}.
    return.
  {label,12}.
    {move,{literal,"same"},{x,0}}.
    return.
  {label,13}.
    {move,{literal,"other"},{x,0}}.
    return.


{function, find, 2, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2354/record_selector.erl",
                     14}]}.
    {func_info,{atom,record_selector},{atom,find},2}.
  {label,15}.
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{1 => {t_atom,[item]}}}}]}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_eq_exact,{f,16},[{x,0},{atom,undefined}]}.
    {move,{atom,default},{x,0}}.
    {call_ext_only,2,{extfunc,proplists,get_value,2}}.
  {label,16}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2354/record_selector.erl",
                     16}]}.
    {call_ext,2,{extfunc,proplists,get_value,2}}.
    {test,is_eq_exact,{f,17},[{x,0},{atom,undefined}]}.
    {move,{y,0},{x,1}}.
    {move,{atom,default},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2354/record_selector.erl",
                     17}]}.
    {call_ext_last,2,{extfunc,proplists,get_value,2},1}.
  {label,17}.
    {deallocate,1}.
    return.


{function, lookup, 2, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2354/record_selector.erl",
                     20}]}.
    {func_info,{atom,record_selector},{atom,lookup},2}.
  {label,19}.
    {test,is_tagged_tuple,{f,18},[{x,0},3,{atom,item}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_eq_exact,{f,20},[{x,0},{atom,undefined}]}.
    {move,{atom,default},{x,0}}.
    {call_ext_only,2,{extfunc,proplists,get_value,2}}.
  {label,20}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2354/record_selector.erl",
                     22}]}.
    {call_ext,2,{extfunc,proplists,get_value,2}}.
    {test,is_eq_exact,{f,21},[{x,0},{atom,undefined}]}.
    {move,{y,0},{x,1}}.
    {move,{atom,default},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2354/record_selector.erl",
                     23}]}.
    {call_ext_last,2,{extfunc,proplists,get_value,2},1}.
  {label,21}.
    {deallocate,1}.
    return.


{function, module_info, 0, 23}.
  {label,22}.
    {line,[]}.
    {func_info,{atom,record_selector},{atom,module_info},0}.
  {label,23}.
    {move,{atom,record_selector},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 25}.
  {label,24}.
    {line,[]}.
    {func_info,{atom,record_selector},{atom,module_info},1}.
  {label,25}.
    {move,{x,0},{x,1}}.
    {move,{atom,record_selector},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
