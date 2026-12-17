{module, tag_returns}.  %% version = 0

{exports, [{distinct,1},
           {mixed,1},
           {module_info,0},
           {module_info,1},
           {plain,1},
           {protected,1}]}.

{attributes, []}.

{labels, 29}.


{function, mixed, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2353/tag_returns.erl",3}]}.
    {func_info,{atom,tag_returns},{atom,mixed},1}.
  {label,2}.
    {test,is_tuple,{f,7},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,1},
                        {list,[2,{f,4},3,{f,3}]}}.
  {label,3}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,1},[{x,1},{atom,denied}]}.
    {jump,{f,6}}.
  {label,4}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {select_val,{x,1},{f,1},{list,[{atom,denied},{f,6},{atom,down},{f,5}]}}.
  {label,5}.
    {move,{atom,down},{x,0}}.
    return.
  {label,6}.
    {move,{atom,denied},{x,0}}.
    return.
  {label,7}.
    {select_val,{x,0},{f,1},{list,[{atom,empty},{f,8},{atom,missing},{f,8}]}}.
  {label,8}.
    return.


{function, plain, 1, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2353/tag_returns.erl",8}]}.
    {func_info,{atom,tag_returns},{atom,plain},1}.
  {label,10}.
    {test,is_tuple,{f,9},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,9},
                        {list,[2,{f,12},3,{f,11}]}}.
  {label,11}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,9},[{x,1},{atom,denied}]}.
    {jump,{f,14}}.
  {label,12}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {select_val,{x,1},{f,9},{list,[{atom,denied},{f,14},{atom,down},{f,13}]}}.
  {label,13}.
    {move,{atom,down},{x,0}}.
    return.
  {label,14}.
    {move,{atom,denied},{x,0}}.
    return.


{function, distinct, 1, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2353/tag_returns.erl",11}]}.
    {func_info,{atom,tag_returns},{atom,distinct},1}.
  {label,16}.
    {test,is_tuple,{f,15},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,15},
                        {list,[2,{f,18},3,{f,17}]}}.
  {label,17}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,15},[{x,1},{atom,denied}]}.
    {move,{atom,refused},{x,0}}.
    return.
  {label,18}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {select_val,{x,1},{f,15},{list,[{atom,denied},{f,20},{atom,down},{f,19}]}}.
  {label,19}.
    {move,{atom,down},{x,0}}.
    return.
  {label,20}.
    {move,{atom,denied},{x,0}}.
    return.


{function, protected, 1, 22}.
  {label,21}.
    {line,[{location,"artifacts/beam-local/part-2353/tag_returns.erl",14}]}.
    {func_info,{atom,tag_returns},{atom,protected},1}.
  {label,22}.
    {allocate,1,1}.
    {'try',{y,0},{f,23}}.
    {line,[{location,"artifacts/beam-local/part-2353/tag_returns.erl",15}]}.
    {call,1,{f,10}}. % plain/1
    {'%',{var_info,{x,0},[{type,{t_atom,[denied,down]}}]}}.
    {try_end,{y,0}}.
    {deallocate,1}.
    return.
  {label,23}.
    {try_case,{y,0}}.
    {test,is_eq_exact,
          {f,24},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
    {test,is_eq_exact,{f,24},[{x,1},{atom,function_clause}]}.
    {move,{atom,missing},{x,0}}.
    {deallocate,1}.
    return.
  {label,24}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.


{function, module_info, 0, 26}.
  {label,25}.
    {line,[]}.
    {func_info,{atom,tag_returns},{atom,module_info},0}.
  {label,26}.
    {move,{atom,tag_returns},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 28}.
  {label,27}.
    {line,[]}.
    {func_info,{atom,tag_returns},{atom,module_info},1}.
  {label,28}.
    {move,{x,0},{x,1}}.
    {move,{atom,tag_returns},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
