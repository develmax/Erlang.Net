{module, watched_exit}.  %% version = 0

{exports, [{finish,1},{module_info,0},{module_info,1},{run,4}]}.

{attributes, []}.

{labels, 30}.


{function, run, 4, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2437/next-probe/watched_exit.erl",
                     3}]}.
    {func_info,{atom,watched_exit},{atom,run},4}.
  {label,2}.
    {allocate,5,4}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,3},{y,1}}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {move,{x,0},{y,4}}.
  {label,3}.
    {loop_rec,{f,21},{x,0}}.
    {test,is_tuple,{f,20},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,20},
                        {list,[2,{f,14},3,{f,4}]}}.
  {label,4}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {test,is_eq_exact,{f,5},[{x,2},{atom,get}]}.
    {test,is_eq_exact,{f,5},[{x,1},{y,4}]}.
    {test_heap,5,1}.
    remove_message.
    {put_tuple2,{x,1},{list,[{atom,answer},{x,0},{y,3},{y,2}]}}.
    {move,{y,4},{x,0}}.
    {line,[{scope,"\t"},
           {location,"artifacts/beam-local/part-2437/next-probe/watched_exit.erl",
                     6}]}.
    send.
    {move,{y,1},{x,3}}.
    {move,{y,2},{x,2}}.
    {move,{y,3},{x,1}}.
    {move,{y,4},{x,0}}.
    {call_last,4,{f,2},5}. % run/4
  {label,5}.
    {test,is_eq_exact,{f,20},[{x,1},{atom,gone}]}.
    {test,is_eq_exact,{f,11},[{x,2},{y,4}]}.
    {move,{x,0},{y,0}}.
    remove_message.
    {move,{y,1},{x,1}}.
    {init_yregs,{list,[{y,1},{y,4}]}}.
    {move,{y,2},{x,0}}.
    {line,[{scope,"\t"},
           {location,"artifacts/beam-local/part-2437/next-probe/watched_exit.erl",
                     15}]}.
    {call,2,{f,23}}. % before/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[ready]}}}}]}}.
    {move,{y,3},{x,2}}.
    {move,{x,0},{y,1}}.
    {move,{y,0},{x,1}}.
    {move,{x,2},{x,0}}.
    {line,[{scope,"\t"},
           {location,"artifacts/beam-local/part-2437/next-probe/watched_exit.erl",
                     16}]}.
    {call_ext,2,{extfunc,erlang,exit,2}}.
  {label,6}.
    {loop_rec,{f,10},{x,0}}.
    {test,is_tagged_tuple,{f,9},[{x,0},3,{atom,gone}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_eq_exact,{f,9},[{x,0},{y,3}]}.
    remove_message.
    {'try',{y,4},{f,7}}.
    {move,{y,2},{x,1}}.
    {move,{atom,finish},{x,2}}.
    {move,{y,1},{x,0}}.
    {init_yregs,{list,[{y,1},{y,2},{y,3}]}}.
    {line,[{scope,"\t"},
           {location,"artifacts/beam-local/part-2437/next-probe/watched_exit.erl",
                     18}]}.
    {apply,1}.
    {try_end,{y,4}}.
    {jump,{f,8}}.
  {label,7}.
    {try_case,{y,4}}.
  {label,8}.
    {move,{y,0},{x,0}}.
    {line,[{scope,[6,7]},
           {location,"artifacts/beam-local/part-2437/next-probe/watched_exit.erl",
                     19}]}.
    {call_ext_last,1,{extfunc,erlang,exit,1},5}.
  {label,9}.
    {loop_rec_end,{f,6}}.
  {label,10}.
    {wait,{f,6}}.
  {label,11}.
    {test,is_eq_exact,{f,20},[{x,2},{y,3}]}.
    {move,{x,0},{y,3}}.
    remove_message.
    {move,{y,1},{x,1}}.
    {init_yregs,{list,[{y,1},{y,4}]}}.
    {move,{y,2},{x,0}}.
    {line,[{scope,[6]},
           {location,"artifacts/beam-local/part-2437/next-probe/watched_exit.erl",
                     21}]}.
    {call,2,{f,23}}. % before/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[ready]}}}}]}}.
    {'try',{y,4},{f,12}}.
    {move,{atom,finish},{x,2}}.
    {move,{y,2},{x,1}}.
    {init_yregs,{list,[{y,2}]}}.
    {line,[{scope,[6]},
           {location,"artifacts/beam-local/part-2437/next-probe/watched_exit.erl",
                     22}]}.
    {apply,1}.
    {try_end,{y,4}}.
    {jump,{f,13}}.
  {label,12}.
    {try_case,{y,4}}.
  {label,13}.
    {move,{y,3},{x,0}}.
    {line,[{scope,[3,4]},
           {location,"artifacts/beam-local/part-2437/next-probe/watched_exit.erl",
                     23}]}.
    {call_ext_last,1,{extfunc,erlang,exit,1},5}.
  {label,14}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_eq_exact,{f,20},[{x,0},{atom,done}]}.
    {test,is_eq_exact,{f,20},[{x,1},{y,4}]}.
    remove_message.
    {move,{y,1},{x,1}}.
    {init_yregs,{list,[{y,1},{y,4}]}}.
    {move,{y,2},{x,0}}.
    {line,[{scope,[3]},
           {location,"artifacts/beam-local/part-2437/next-probe/watched_exit.erl",
                     9}]}.
    {call,2,{f,23}}. % before/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[ready]}}}}]}}.
    {move,{x,0},{y,1}}.
    {move,{y,3},{x,0}}.
    {move,{atom,shutdown},{x,1}}.
    {line,[{scope,[3]},
           {location,"artifacts/beam-local/part-2437/next-probe/watched_exit.erl",
                     10}]}.
    {call_ext,2,{extfunc,erlang,exit,2}}.
  {label,15}.
    {loop_rec,{f,19},{x,0}}.
    {test,is_tagged_tuple,{f,18},[{x,0},3,{atom,gone}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_eq_exact,{f,18},[{x,0},{y,3}]}.
    remove_message.
    {'try',{y,4},{f,16}}.
    {move,{y,2},{x,1}}.
    {move,{atom,finish},{x,2}}.
    {move,{y,1},{x,0}}.
    {init_yregs,{list,[{y,1},{y,2},{y,3}]}}.
    {line,[{scope,[3]},
           {location,"artifacts/beam-local/part-2437/next-probe/watched_exit.erl",
                     12}]}.
    {apply,1}.
    {try_end,{y,4}}.
    {jump,{f,17}}.
  {label,16}.
    {try_case,{y,4}}.
  {label,17}.
    {move,{atom,normal},{x,0}}.
    {line,[{scope,[0,1]},
           {location,"artifacts/beam-local/part-2437/next-probe/watched_exit.erl",
                     13}]}.
    {call_ext_last,1,{extfunc,erlang,exit,1},5}.
  {label,18}.
    {loop_rec_end,{f,15}}.
  {label,19}.
    {wait,{f,15}}.
  {label,20}.
    remove_message.
    {move,{y,1},{x,3}}.
    {move,{y,2},{x,2}}.
    {move,{y,3},{x,1}}.
    {move,{y,4},{x,0}}.
    {call_last,4,{f,2},5}. % run/4
  {label,21}.
    {wait,{f,3}}.


{function, before, 2, 23}.
  {label,22}.
    {line,[{location,"artifacts/beam-local/part-2437/next-probe/watched_exit.erl",
                     26}]}.
    {func_info,{atom,watched_exit},{atom,before},2}.
  {label,23}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{atom,ready},{x,1}]}}.
    return.


{function, finish, 1, 25}.
  {label,24}.
    {line,[{location,"artifacts/beam-local/part-2437/next-probe/watched_exit.erl",
                     27}]}.
    {func_info,{atom,watched_exit},{atom,finish},1}.
  {label,25}.
    {allocate,0,1}.
    {move,{x,0},{x,1}}.
    {bif,self,{f,0},[],{x,0}}.
    send.
    {move,{atom,ignored},{x,0}}.
    {call_ext_last,1,{extfunc,erlang,exit,1},0}.


{function, module_info, 0, 27}.
  {label,26}.
    {line,[]}.
    {func_info,{atom,watched_exit},{atom,module_info},0}.
  {label,27}.
    {move,{atom,watched_exit},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 29}.
  {label,28}.
    {line,[]}.
    {func_info,{atom,watched_exit},{atom,module_info},1}.
  {label,29}.
    {move,{x,0},{x,1}}.
    {move,{atom,watched_exit},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
