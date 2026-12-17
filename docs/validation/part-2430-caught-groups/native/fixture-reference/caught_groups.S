{module, caught_groups}.  %% version = 0

{exports, [{acquire,5},
           {begin_op,2},
           {effect,3},
           {module_info,0},
           {module_info,1},
           {open,3},
           {run,7}]}.

{attributes, []}.

{labels, 29}.


{function, run, 7, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2430/next-probe/caught_groups.erl",
                     3}]}.
    {func_info,{atom,caught_groups},{atom,run},7}.
  {label,2}.
    {allocate,4,7}.
    {move,{x,3},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {'catch',{y,3},{f,3}}.
    {move,{x,3},{x,1}}.
    {move,{x,5},{x,3}}.
    {move,{x,2},{x,0}}.
    {move,{x,4},{x,2}}.
    {move,{x,6},{x,4}}.
    {line,[{location,"artifacts/beam-local/part-2430/next-probe/caught_groups.erl",
                     4}]}.
    {call,5,{f,8}}. % acquire/5
  {label,3}.
    {catch_end,{y,3}}.
    {move,{x,0},{y,3}}.
    {test,is_tagged_tuple,{f,4},[{y,3},3,{atom,ready}]}.
    {test_heap,6,0}.
    {bif,self,{f,0},[],{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,ready},{x,0}]}}.
    {put_tuple2,{x,1},{list,[{y,2},{x,0}]}}.
    {move,{y,0},{y,2}}.
    {trim,1,3}.
    {move,{y,0},{x,0}}.
    {line,[{scope,[1,2]},
           {location,"artifacts/beam-local/part-2430/next-probe/caught_groups.erl",
                     6}]}.
    send.
    {get_tuple_element,{y,2},1,{x,1}}.
    {get_tuple_element,{y,2},2,{x,3}}.
    {move,{y,1},{x,2}}.
    {move,{y,0},{x,0}}.
    {call_last,4,{f,6},3}. % loop/4
  {label,4}.
    {test_heap,3,0}.
    {put_tuple2,{x,1},{list,[{y,2},{y,3}]}}.
    {move,{y,1},{x,0}}.
    {line,[{scope,[0]},
           {location,"artifacts/beam-local/part-2430/next-probe/caught_groups.erl",
                     8}]}.
    send.
    {deallocate,4}.
    return.


{function, loop, 4, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2430/next-probe/caught_groups.erl",
                     10}]}.
    {func_info,{atom,caught_groups},{atom,loop},4}.
  {label,6}.
    {test_heap,5,4}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2},{x,3}]}}.
    return.


{function, acquire, 5, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2430/next-probe/caught_groups.erl",
                     11}]}.
    {func_info,{atom,caught_groups},{atom,acquire},5}.
  {label,8}.
    {allocate,5,5}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{x,4},{y,2}}.
    {move,{x,3},{y,3}}.
    {move,{x,0},{y,4}}.
    {line,[{location,"artifacts/beam-local/part-2430/next-probe/caught_groups.erl",
                     12}]}.
    {call,3,{f,12}}. % open/3
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,none,none,none,
                     [{{2,{t_atom,[bad]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[bad]},
                             2 =>
                                 {t_tuple,2,true,
                                     #{2 => {t_tuple,2,false,#{}}}}}}},
                      {{3,{t_atom,[ready]}},
                       {t_tuple,3,true,#{1 => {t_atom,[ready]}}}}],
                     none,none}}]}}.
    {move,{x,0},{y,1}}.
    {test,test_arity,{f,10},[{x,0},3]}.
    {get_tuple_element,{x,0},1,{y,0}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2430/next-probe/caught_groups.erl",
                     14}]}.
    {call_ext,1,{extfunc,erlang,link,1}}.
    {move,{y,2},{x,2}}.
    {move,{y,4},{x,1}}.
    {move,{y,3},{x,0}}.
    {init_yregs,{list,[{y,2},{y,3},{y,4}]}}.
    {line,[{location,"artifacts/beam-local/part-2430/next-probe/caught_groups.erl",
                     15}]}.
    {call_ext,3,{extfunc,caught_groups,effect,3}}.
    {move,{x,0},{y,4}}.
    {test,is_eq_exact,{f,9},[{x,0},{atom,pass}]}.
    {move,{y,1},{x,0}}.
    {deallocate,5}.
    return.
  {label,9}.
    {move,{y,0},{x,0}}.
    {trim,4,1}.
    {line,[{location,"artifacts/beam-local/part-2430/next-probe/caught_groups.erl",
                     17}]}.
    {call_ext,1,{extfunc,erlang,unlink,1}}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,10}.
    {deallocate,5}.
    return.


{function, open, 3, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2430/next-probe/caught_groups.erl",
                     21}]}.
    {func_info,{atom,caught_groups},{atom,open},3}.
  {label,12}.
    {allocate,4,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {'catch',{y,3},{f,13}}.
    {move,{atom,begin_op},{x,3}}.
    {swap,{x,1},{x,2}}.
    {line,[{location,"artifacts/beam-local/part-2430/next-probe/caught_groups.erl",
                     22}]}.
    {apply,2}.
  {label,13}.
    {catch_end,{y,3}}.
    {test,is_tuple,{f,19},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,19},
                        {list,[2,{f,15},3,{f,14}]}}.
  {label,14}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,19},[{x,1},{atom,ready}]}.
    {deallocate,4}.
    return.
  {label,15}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {select_val,{x,1},
                {f,19},
                {list,[{atom,'EXIT'},
                       {f,18},
                       {atom,bad},
                       {f,17},
                       {atom,ready},
                       {f,16}]}}.
  {label,16}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{atom,ready},{x,2},nil]}}.
    {deallocate,4}.
    return.
  {label,17}.
    {test_heap,14,3}.
    {put_list,{y,0},nil,{x,0}}.
    {put_list,{y,2},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{y,1},{atom,begin_op},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{x,2},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,bad},{x,0}]}}.
    {deallocate,4}.
    return.
  {label,18}.
    {test,is_eq_exact,{f,19},[{x,2},{atom,normal}]}.
    {test_heap,14,0}.
    {put_list,{y,0},nil,{x,0}}.
    {put_list,{y,2},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{y,1},{atom,begin_op},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{literal,{'EXIT',normal}},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,bad},{x,0}]}}.
    {deallocate,4}.
    return.
  {label,19}.
    {test_heap,17,1}.
    {put_list,{y,0},nil,{x,1}}.
    {put_list,{y,2},{x,1},{x,1}}.
    {put_tuple2,{x,1},{list,[{y,1},{atom,begin_op},{x,1}]}}.
    {put_tuple2,{x,0},{list,[{x,1},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,wrong},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{atom,bad},{x,0}]}}.
    {deallocate,4}.
    return.


{function, begin_op, 2, 21}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2430/next-probe/caught_groups.erl",
                     29}]}.
    {func_info,{atom,caught_groups},{atom,begin_op},2}.
  {label,21}.
    {test,is_eq_exact,{f,22},[{x,0},{atom,stop}]}.
    {move,{atom,normal},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,exit,1}}.
  {label,22}.
    {move,{x,1},{x,0}}.
    return.


{function, effect, 3, 24}.
  {label,23}.
    {line,[{location,"artifacts/beam-local/part-2430/next-probe/caught_groups.erl",
                     31}]}.
    {func_info,{atom,caught_groups},{atom,effect},3}.
  {label,24}.
    return.


{function, module_info, 0, 26}.
  {label,25}.
    {line,[]}.
    {func_info,{atom,caught_groups},{atom,module_info},0}.
  {label,26}.
    {move,{atom,caught_groups},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 28}.
  {label,27}.
    {line,[]}.
    {func_info,{atom,caught_groups},{atom,module_info},1}.
  {label,28}.
    {move,{x,0},{x,1}}.
    {move,{atom,caught_groups},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
