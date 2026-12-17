{module, typed_mail}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,2}]}.

{attributes, []}.

{labels, 24}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2434/next-probe/typed_mail.erl",
                     4}]}.
    {func_info,{atom,typed_mail},{atom,run},2}.
  {label,2}.
    {test_heap,5,2}.
    {put_tuple2,{x,1},{list,[{atom,s},{x,1},nil,{integer,0}]}}.
    {call_only,2,{f,4}}. % loop/2


{function, loop, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2434/next-probe/typed_mail.erl",
                     5}]}.
    {func_info,{atom,typed_mail},{atom,loop},2}.
  {label,4}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,4,true,
                                   #{1 => {t_atom,[s]},
                                     4 => {t_integer,any}}}}]}}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
  {label,5}.
    {loop_rec,{f,13},{x,0}}.
    {bif,element,{f,6},[{integer,1},{x,0}],{x,1}}.
    {test,is_eq_exact,{f,6},[{x,1},{atom,relay}]}.
    remove_message.
    {move,{y,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2434/next-probe/typed_mail.erl",
                     8}]}.
    {call,2,{f,15}}. % report/2
    {move,{y,0},{x,1}}.
    {move,{y,1},{x,0}}.
    {call_last,2,{f,4},2}. % loop/2
  {label,6}.
    {test,is_tuple,{f,12},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,12},
                        {list,[2,{f,11},3,{f,7}]}}.
  {label,7}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {get_tuple_element,{x,0},2,{x,3}}.
    {test,is_eq_exact,{f,12},[{x,1},{atom,gone}]}.
    {test,is_eq_exact,{f,8},[{x,2},{y,1}]}.
    {move,{x,3},{x,0}}.
    remove_message.
    {move,{y,0},{x,1}}.
    {call_last,2,{f,19},2}. % stop/2
  {label,8}.
    {get_tuple_element,{y,0},1,{x,0}}.
    {test,is_eq_exact,{f,9},[{x,0},{x,2}]}.
    {test_heap,5,4}.
    {move,{x,3},{x,0}}.
    remove_message.
    {update_record,{atom,reuse},
                   4,
                   {tr,{y,0},
                       {t_tuple,4,true,
                                #{1 => {t_atom,[s]},4 => {t_integer,any}}}},
                   {x,1},
                   {list,[2,{atom,none}]}}.
    {call_last,2,{f,19},2}. % stop/2
  {label,9}.
    {test,is_eq_exact,{f,10},[{x,3},{atom,late}]}.
    remove_message.
    {move,{y,0},{x,1}}.
    {move,{atom,closed},{x,0}}.
    {call_last,2,{f,19},2}. % stop/2
  {label,10}.
    {move,{x,2},{x,0}}.
    remove_message.
    {get_tuple_element,{y,0},2,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2434/next-probe/typed_mail.erl",
                     15}]}.
    {call_ext,2,{extfunc,lists,delete,2}}.
    {get_tuple_element,{y,0},3,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2434/next-probe/typed_mail.erl",
                     16}]}.
    {gc_bif,'-',{f,0},2,[{tr,{x,1},{t_integer,any}},{integer,1}],{x,1}}.
    {test_heap,5,2}.
    {update_record,{atom,copy},
                   4,
                   {tr,{y,0},
                       {t_tuple,4,true,
                                #{1 => {t_atom,[s]},4 => {t_integer,any}}}},
                   {x,1},
                   {list,[3,{x,0},4,{tr,{x,1},{t_integer,any}}]}}.
    {move,{y,1},{x,0}}.
    {call_last,2,{f,4},2}. % loop/2
  {label,11}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,12},[{x,1},{atom,ask}]}.
    remove_message.
    {get_tuple_element,{x,0},1,{x,0}}.
    {move,{literal,{reply,ok}},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2434/next-probe/typed_mail.erl",
                     19}]}.
    send.
    {move,{y,0},{x,1}}.
    {move,{y,1},{x,0}}.
    {call_last,2,{f,4},2}. % loop/2
  {label,12}.
    remove_message.
    {move,{y,0},{x,1}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2434/next-probe/typed_mail.erl",
                     22}]}.
    {call,2,{f,17}}. % update/2
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,4,true,
                                   #{1 => {t_atom,[s]},
                                     4 => {t_integer,any}}}}]}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,4},1}. % loop/2
  {label,13}.
    {wait,{f,5}}.


{function, report, 2, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2434/next-probe/typed_mail.erl",
                     25}]}.
    {func_info,{atom,typed_mail},{atom,report},2}.
  {label,15}.
    {'%',{var_info,{x,0},[{type,{t_tuple,1,false,#{}}}]}}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,4,true,
                                   #{1 => {t_atom,[s]},
                                     4 => {t_integer,any}}}}]}}.
    {test,is_tagged_tuple,
          {f,14},
          [{tr,{x,0},{t_tuple,1,false,#{}}},2,{atom,relay}]}.
    {allocate,0,2}.
    {get_tuple_element,{x,0},1,{x,0}}.
    send.
    {deallocate,0}.
    return.


{function, update, 2, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2434/next-probe/typed_mail.erl",
                     26}]}.
    {func_info,{atom,typed_mail},{atom,update},2}.
  {label,17}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,4,true,
                                   #{1 => {t_atom,[s]},
                                     4 => {t_integer,any}}}}]}}.
    {move,{x,1},{x,0}}.
    return.


{function, stop, 2, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2434/next-probe/typed_mail.erl",
                     27}]}.
    {func_info,{atom,typed_mail},{atom,stop},2}.
  {label,19}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,4,true,
                                   #{1 => {t_atom,[s]},
                                     4 => {t_integer,any}}}}]}}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, module_info, 0, 21}.
  {label,20}.
    {line,[]}.
    {func_info,{atom,typed_mail},{atom,module_info},0}.
  {label,21}.
    {move,{atom,typed_mail},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 23}.
  {label,22}.
    {line,[]}.
    {func_info,{atom,typed_mail},{atom,module_info},1}.
  {label,23}.
    {move,{x,0},{x,1}}.
    {move,{atom,typed_mail},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
