{module, projected_trim}.  %% version = 0

{exports, [{keep,2},{module_info,0},{module_info,1},{run,2}]}.

{attributes, []}.

{labels, 16}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2479/next-probe/projected_trim.erl",
                     3}]}.
    {func_info,{atom,projected_trim},{atom,run},2}.
  {label,2}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {move,{atom,read},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2479/next-probe/projected_trim.erl",
                     4}]}.
    {call_ext,2,{extfunc,lists,member,2}}.
    {test,is_eq_exact,{f,3},[{x,0},{atom,true}]}.
    {move,{literal,[last]},{x,1}}.
    {move,{y,0},{x,0}}.
    {trim,1,0}.
    {line,[{location,"artifacts/beam-local/part-2479/next-probe/projected_trim.erl",
                     6}]}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {call,1,{f,10}}. % fetch/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,
                     {t_atom,[missing]},
                     none,none,
                     [{{2,{t_atom,[ok]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[ok]},2 => {t_bitstring,8,false}}}}],
                     none,none}}]}}.
    {test,is_tuple,
          {f,4},
          [{tr,{x,0},
               {t_union,{t_atom,[missing]},
                        none,none,
                        [{{2,{t_atom,[ok]}},
                          {t_tuple,2,true,
                                   #{1 => {t_atom,[ok]},
                                     2 => {t_bitstring,8,false}}}}],
                        none,none}}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2479/next-probe/projected_trim.erl",
                     7}]}.
    {call_ext,1,{extfunc,erlang,binary_to_list,1}}.
    {move,{literal,[last]},{x,1}}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {test_heap,2,1}.
    {put_list,{atom,first},{x,0},{x,0}}.
    {deallocate,0}.
    return.
  {label,3}.
    {move,{atom,none},{x,0}}.
    {deallocate,1}.
    return.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2479/next-probe/projected_trim.erl",
                     6}]}.
    {badmatch,{atom,missing}}.


{function, keep, 2, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2479/next-probe/projected_trim.erl",
                     10}]}.
    {func_info,{atom,projected_trim},{atom,keep},2}.
  {label,6}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {move,{atom,read},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2479/next-probe/projected_trim.erl",
                     11}]}.
    {call_ext,2,{extfunc,lists,member,2}}.
    {test,is_eq_exact,{f,7},[{x,0},{atom,true}]}.
    {move,{literal,[last]},{x,1}}.
    {move,{y,0},{x,0}}.
    {init_yregs,{list,[{y,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2479/next-probe/projected_trim.erl",
                     13}]}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {call,1,{f,10}}. % fetch/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,
                     {t_atom,[missing]},
                     none,none,
                     [{{2,{t_atom,[ok]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[ok]},2 => {t_bitstring,8,false}}}}],
                     none,none}}]}}.
    {test,is_tuple,
          {f,8},
          [{tr,{x,0},
               {t_union,{t_atom,[missing]},
                        none,none,
                        [{{2,{t_atom,[ok]}},
                          {t_tuple,2,true,
                                   #{1 => {t_atom,[ok]},
                                     2 => {t_bitstring,8,false}}}}],
                        none,none}}]}.
    {get_tuple_element,{x,0},1,{y,0}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2479/next-probe/projected_trim.erl",
                     14}]}.
    {call_ext,1,{extfunc,erlang,binary_to_list,1}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{x,0},{y,0}]}}.
    {deallocate,1}.
    return.
  {label,7}.
    {move,{atom,none},{x,0}}.
    {deallocate,1}.
    return.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2479/next-probe/projected_trim.erl",
                     13}]}.
    {badmatch,{atom,missing}}.


{function, fetch, 1, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2479/next-probe/projected_trim.erl",
                     17}]}.
    {func_info,{atom,projected_trim},{atom,fetch},1}.
  {label,10}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_eq_exact,
          {f,11},
          [{tr,{x,0},{t_list,any,nil}},{literal,[bad,last]}]}.
    {move,{atom,missing},{x,0}}.
    return.
  {label,11}.
    {allocate,0,1}.
    {move,{x,0},{x,1}}.
    {move,{atom,last},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2479/next-probe/projected_trim.erl",
                     18}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{literal,{ok,<<"*">>}},{x,0}}.
    {deallocate,0}.
    return.


{function, module_info, 0, 13}.
  {label,12}.
    {line,[]}.
    {func_info,{atom,projected_trim},{atom,module_info},0}.
  {label,13}.
    {move,{atom,projected_trim},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 15}.
  {label,14}.
    {line,[]}.
    {func_info,{atom,projected_trim},{atom,module_info},1}.
  {label,15}.
    {move,{x,0},{x,1}}.
    {move,{atom,projected_trim},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
