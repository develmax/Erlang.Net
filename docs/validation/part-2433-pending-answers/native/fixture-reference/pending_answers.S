{module, pending_answers}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,2}]}.

{attributes, []}.

{labels, 20}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2433/next-probe/pending_answers.erl",
                     4}]}.
    {func_info,{atom,pending_answers},{atom,run},2}.
  {label,2}.
    {test_heap,4,2}.
    {put_tuple2,{x,1},{list,[{atom,ctx},{x,1},{atom,undefined}]}}.
    {call_only,2,{f,4}}. % dispatch/2


{function, dispatch, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2433/next-probe/pending_answers.erl",
                     5}]}.
    {func_info,{atom,pending_answers},{atom,dispatch},2}.
  {label,4}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[ctx]},
                                     3 => {t_atom,[undefined]}}}}]}}.
    {test,is_tuple,{f,10},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,10},
                        {list,[3,{f,6},4,{f,5}]}}.
  {label,5}.
    {get_tuple_element,{x,0},0,{x,2}}.
    {test,is_eq_exact,{f,10},[{x,2},{atom,answer}]}.
    {allocate,3,2}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {get_tuple_element,{x,1},1,{x,2}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {move,{integer,1},{x,1}}.
    {line,[{scope,[2]},
           {location,"artifacts/beam-local/part-2433/next-probe/pending_answers.erl",
                     11}]}.
    {call_ext,3,{extfunc,lists,keytake,3}}.
    {move,{x,0},{y,0}}.
    {test,is_tagged_tuple,{f,11},[{x,0},3,{atom,value}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_tuple,{f,11},[{x,0}]}.
    {test,test_arity,{f,11},[{x,0},3]}.
    {test_heap,6,1}.
    {get_tuple_element,{y,2},2,{x,1}}.
    {get_tuple_element,{y,2},3,{x,2}}.
    {get_tuple_element,{x,0},1,{x,3}}.
    {put_tuple2,{x,1},{list,[{x,1},{x,2}]}}.
    {put_tuple2,{x,1},{list,[{x,3},{x,1}]}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {move,{y,0},{y,2}}.
    {trim,1,2}.
    {line,[{scope,[2]},
           {location,"artifacts/beam-local/part-2433/next-probe/pending_answers.erl",
                     12}]}.
    send.
    {test_heap,4,0}.
    {get_tuple_element,{y,1},2,{x,0}}.
    {update_record,{atom,inplace},
                   3,
                   {tr,{y,0},
                       {t_tuple,3,true,
                                #{1 => {t_atom,[ctx]},
                                  3 => {t_atom,[undefined]}}}},
                   {x,0},
                   {list,[2,{x,0}]}}.
    {deallocate,2}.
    return.
  {label,6}.
    {get_tuple_element,{x,0},0,{x,2}}.
    {get_tuple_element,{x,0},1,{x,3}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {select_val,{x,2},{f,10},{list,[{atom,ask},{f,9},{atom,done},{f,7}]}}.
  {label,7}.
    {allocate,3,4}.
    {move,{x,3},{y,0}}.
    {move,{x,0},{y,1}}.
    {'try',{y,2},{f,8}}.
    {move,{atom,closed},{x,0}}.
    {line,[{scope,[2]},
           {location,"artifacts/beam-local/part-2433/next-probe/pending_answers.erl",
                     7}]}.
    {call,2,{f,15}}. % finish/2
    {'%',{var_info,{x,0},[{type,none}]}}.
  {label,8}.
    {try_case,{y,2}}.
    {test_heap,3,0}.
    {put_tuple2,{x,1},{list,[{y,0},{atom,ack}]}}.
    {move,{y,1},{x,0}}.
    {trim,3,0}.
    {line,[{scope,[1,2]},
           {location,"artifacts/beam-local/part-2433/next-probe/pending_answers.erl",
                     8}]}.
    send.
    {move,{atom,ended},{x,0}}.
    {line,[{scope,[1,2]},
           {location,"artifacts/beam-local/part-2433/next-probe/pending_answers.erl",
                     9}]}.
    {call_ext_last,1,{extfunc,erlang,exit,1},0}.
  {label,9}.
    {move,{x,0},{x,2}}.
    {move,{x,1},{x,0}}.
    {move,{x,3},{x,1}}.
    {call_only,3,{f,13}}. % request/3
  {label,10}.
    {move,{x,1},{x,0}}.
    return.
  {label,11}.
    {line,[{scope,[2]},
           {location,"artifacts/beam-local/part-2433/next-probe/pending_answers.erl",
                     11}]}.
    {badmatch,{y,0}}.


{function, request, 3, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2433/next-probe/pending_answers.erl",
                     15}]}.
    {func_info,{atom,pending_answers},{atom,request},3}.
  {label,13}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[ctx]},
                                     3 => {t_atom,[undefined]}}}}]}}.
    {test_heap,4,3}.
    {put_tuple2,{x,0},{list,[{x,1},{x,2},{x,0}]}}.
    return.


{function, finish, 2, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2433/next-probe/pending_answers.erl",
                     16}]}.
    {func_info,{atom,pending_answers},{atom,finish},2}.
  {label,15}.
    {'%',{var_info,{x,0},[{type,{t_atom,[closed]}}]}}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[ctx]},
                                     3 => {t_atom,[undefined]}}}}]}}.
    {call_ext_only,1,{extfunc,erlang,exit,1}}.


{function, module_info, 0, 17}.
  {label,16}.
    {line,[]}.
    {func_info,{atom,pending_answers},{atom,module_info},0}.
  {label,17}.
    {move,{atom,pending_answers},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 19}.
  {label,18}.
    {line,[]}.
    {func_info,{atom,pending_answers},{atom,module_info},1}.
  {label,19}.
    {move,{x,0},{x,1}}.
    {move,{atom,pending_answers},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
