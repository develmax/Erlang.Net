{module, protected_values}.  %% version = 0

{exports, [{changed,1},{invoke,1},{module_info,0},{module_info,1},{strict,1}]}.

{attributes, [{on_load,[{boot,0}]}]}.

{labels, 27}.


{function, boot, 0, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2357/protected_values.erl",
                     4}]}.
    {func_info,{atom,protected_values},{atom,boot},0}.
  {label,2}.
    {move,{atom,ok},{x,0}}.
    return.


{function, invoke, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2357/protected_values.erl",
                     5}]}.
    {func_info,{atom,protected_values},{atom,invoke},1}.
  {label,4}.
    {allocate_heap,1,4,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{atom,start},{x,0},{x,1}}.
    {'try',{y,0},{f,5}}.
    {move,{atom,call},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2357/protected_values.erl",
                     7}]}.
    {call,2,{f,18}}. % perform/2
    {'%',{var_info,{x,0},
                   [{type,{t_union,{t_atom,[no]},
                                   none,none,
                                   [{{2,{t_atom,[ok]}},
                                     {t_tuple,2,true,#{1 => {t_atom,[ok]}}}}],
                                   none,none}}]}}.
    {try_end,{y,0}}.
    {deallocate,1}.
    return.
  {label,5}.
    {try_case,{y,0}}.
    {test,is_eq_exact,
          {f,6},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
    {test_heap,6,2}.
    {put_tuple2,{x,0},{list,[{atom,reason},{x,1}]}}.
    {put_tuple2,{x,0},{list,[{atom,failed},{x,0}]}}.
    {deallocate,1}.
    return.
  {label,6}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.


{function, changed, 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2357/protected_values.erl",
                     11}]}.
    {func_info,{atom,protected_values},{atom,changed},1}.
  {label,8}.
    {allocate_heap,1,4,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{atom,start},{x,0},{x,1}}.
    {'try',{y,0},{f,10}}.
    {move,{atom,call},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2357/protected_values.erl",
                     13}]}.
    {call,2,{f,18}}. % perform/2
    {'%',{var_info,{x,0},
                   [{type,{t_union,{t_atom,[no]},
                                   none,none,
                                   [{{2,{t_atom,[ok]}},
                                     {t_tuple,2,true,#{1 => {t_atom,[ok]}}}}],
                                   none,none}}]}}.
    {try_end,{y,0}}.
    {test,is_tuple,
          {f,9},
          [{tr,{x,0},
               {t_union,{t_atom,[no]},
                        none,none,
                        [{{2,{t_atom,[ok]}},
                          {t_tuple,2,true,#{1 => {t_atom,[ok]}}}}],
                        none,none}}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {deallocate,1}.
    return.
  {label,9}.
    {deallocate,1}.
    return.
  {label,10}.
    {try_case,{y,0}}.
    {test,is_eq_exact,
          {f,11},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
    {test_heap,6,2}.
    {put_tuple2,{x,0},{list,[{atom,reason},{x,1}]}}.
    {put_tuple2,{x,0},{list,[{atom,failed},{x,0}]}}.
    {deallocate,1}.
    return.
  {label,11}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.


{function, strict, 1, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2357/protected_values.erl",
                     17}]}.
    {func_info,{atom,protected_values},{atom,strict},1}.
  {label,13}.
    {allocate_heap,1,4,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{atom,start},{x,0},{x,1}}.
    {'try',{y,0},{f,14}}.
    {move,{atom,call},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2357/protected_values.erl",
                     19}]}.
    {call,2,{f,18}}. % perform/2
    {'%',{var_info,{x,0},
                   [{type,{t_union,{t_atom,[no]},
                                   none,none,
                                   [{{2,{t_atom,[ok]}},
                                     {t_tuple,2,true,#{1 => {t_atom,[ok]}}}}],
                                   none,none}}]}}.
    {try_end,{y,0}}.
    {test,is_tuple,
          {f,16},
          [{tr,{x,0},
               {t_union,{t_atom,[no]},
                        none,none,
                        [{{2,{t_atom,[ok]}},
                          {t_tuple,2,true,#{1 => {t_atom,[ok]}}}}],
                        none,none}}]}.
    {deallocate,1}.
    return.
  {label,14}.
    {try_case,{y,0}}.
    {test,is_eq_exact,
          {f,15},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
    {test_heap,6,2}.
    {put_tuple2,{x,0},{list,[{atom,reason},{x,1}]}}.
    {put_tuple2,{x,0},{list,[{atom,failed},{x,0}]}}.
    {deallocate,1}.
    return.
  {label,15}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.
  {label,16}.
    {line,[{scope,[2]},
           {location,"artifacts/beam-local/part-2357/protected_values.erl",
                     19}]}.
    {try_case_end,{atom,no}}.


{function, perform, 2, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2357/protected_values.erl",
                     22}]}.
    {func_info,{atom,protected_values},{atom,perform},2}.
  {label,18}.
    {'%',{var_info,{x,0},[{type,{t_atom,[call]}}]}}.
    {'%',{var_info,{x,1},[{type,{t_cons,any,nil}}]}}.
    {get_tl,{x,1},{x,2}}.
    {test,is_nonempty_list,{f,17},[{x,2}]}.
    {get_list,{x,2},{x,3},{x,2}}.
    {select_val,{x,3},
                {f,22},
                {list,[{atom,boom},
                       {f,21},
                       {atom,no},
                       {f,20},
                       {atom,raised},
                       {f,19}]}}.
  {label,19}.
    {test,is_nil,{f,17},[{tr,{x,2},{t_list,any,nil}}]}.
    {move,{atom,raised},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2357/protected_values.erl",
                     23}]}.
    {call_ext_only,1,{extfunc,erlang,throw,1}}.
  {label,20}.
    {test,is_nil,{f,17},[{tr,{x,2},{t_list,any,nil}}]}.
    {move,{atom,no},{x,0}}.
    return.
  {label,21}.
    {test,is_nil,{f,17},[{tr,{x,2},{t_list,any,nil}}]}.
    {move,{atom,oops},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2357/protected_values.erl",
                     22}]}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
  {label,22}.
    {test,is_nil,{f,17},[{tr,{x,2},{t_list,any,nil}}]}.
    {test_heap,3,4}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,3}]}}.
    return.


{function, module_info, 0, 24}.
  {label,23}.
    {line,[]}.
    {func_info,{atom,protected_values},{atom,module_info},0}.
  {label,24}.
    {move,{atom,protected_values},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 26}.
  {label,25}.
    {line,[]}.
    {func_info,{atom,protected_values},{atom,module_info},1}.
  {label,26}.
    {move,{x,0},{x,1}}.
    {move,{atom,protected_values},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
