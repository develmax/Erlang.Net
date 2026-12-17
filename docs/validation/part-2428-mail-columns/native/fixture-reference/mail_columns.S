{module, mail_columns}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,2},{send,4},{stop,2}]}.

{attributes, []}.

{labels, 29}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2428/next-probe/mail_columns.erl",
                     3}]}.
    {func_info,{atom,mail_columns},{atom,run},2}.
  {label,2}.
    {allocate,3,2}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {call_ext,0,{extfunc,erlang,make_ref,0}}.
    {test_heap,8,1}.
    {bif,self,{f,0},[],{x,1}}.
    {put_list,{y,1},nil,{x,2}}.
    {put_list,{x,1},{x,2},{x,1}}.
    {put_list,{y,2},{x,1},{x,1}}.
    {put_list,{x,0},{x,1},{x,2}}.
    {move,{x,0},{y,0}}.
    {move,{atom,send},{x,1}}.
    {move,{atom,mail_columns},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2428/next-probe/mail_columns.erl",
                     5}]}.
    {call_ext,3,{extfunc,erlang,spawn_link,3}}.
    {move,{y,0},{x,1}}.
    {move,{y,1},{x,3}}.
    {move,{y,2},{x,2}}.
    {call_last,4,{f,6},3}. % loop/4


{function, send, 4, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2428/next-probe/mail_columns.erl",
                     7}]}.
    {func_info,{atom,mail_columns},{atom,send},4}.
  {label,4}.
    {allocate_heap,0,6,4}.
    {put_tuple2,{x,1},{list,[{x,1},{x,3}]}}.
    {put_tuple2,{x,1},{list,[{x,0},{x,1}]}}.
    {move,{x,2},{x,0}}.
    send.
    {deallocate,0}.
    return.


{function, loop, 4, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2428/next-probe/mail_columns.erl",
                     8}]}.
    {func_info,{atom,mail_columns},{atom,loop},4}.
  {label,6}.
    {'%',{var_info,{x,0},[{type,pid}]}}.
    {'%',{var_info,{x,1},[{type,reference}]}}.
    {allocate,4,4}.
    {move,{x,3},{y,0}}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {move,{x,0},{y,3}}.
  {label,7}.
    {loop_rec,{f,13},{x,0}}.
    {bif,element,{f,8},[{integer,1},{x,0}],{x,1}}.
    {test,is_eq_exact,{f,8},[{x,1},{atom,trace}]}.
    remove_message.
    {move,{y,1},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2428/next-probe/mail_columns.erl",
                     11}]}.
    {call,2,{f,21}}. % log/2
    {move,{y,0},{x,3}}.
    {move,{y,1},{x,2}}.
    {move,{y,2},{x,1}}.
    {move,{y,3},{x,0}}.
    {call_last,4,{f,6},4}. % loop/4
  {label,8}.
    {test,is_tuple,{f,12},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,12},
                        {list,[2,{f,10},3,{f,9}]}}.
  {label,9}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {test,is_eq_exact,{f,12},[{x,1},{atom,gone}]}.
    {test,is_eq_exact,{f,12},[{x,2},{tr,{y,3},pid}]}.
    {test_heap,3,1}.
    {get_tuple_element,{x,0},2,{x,0}}.
    remove_message.
    {put_tuple2,{x,0},{list,[{atom,failed},{x,0}]}}.
    {deallocate,4}.
    return.
  {label,10}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {test,is_eq_exact,{f,11},[{x,1},{tr,{y,2},reference}]}.
    {move,{x,2},{x,0}}.
    remove_message.
    {deallocate,4}.
    return.
  {label,11}.
    {test,is_eq_exact,{f,12},[{x,1},{atom,kind}]}.
    {test_heap,3,3}.
    {move,{x,2},{x,0}}.
    remove_message.
    {put_tuple2,{x,1},{list,[{atom,info},{y,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2428/next-probe/mail_columns.erl",
                     16}]}.
    send.
    {move,{y,0},{x,3}}.
    {move,{y,1},{x,2}}.
    {move,{y,2},{x,1}}.
    {move,{y,3},{x,0}}.
    {call_last,4,{f,6},4}. % loop/4
  {label,12}.
    remove_message.
    {move,{y,1},{x,1}}.
    {move,{y,0},{y,1}}.
    {trim,1,3}.
    {line,[{location,"artifacts/beam-local/part-2428/next-probe/mail_columns.erl",
                     19}]}.
    {call,2,{f,23}}. % update/2
    {move,{x,0},{x,2}}.
    {move,{y,0},{x,3}}.
    {move,{y,1},{x,1}}.
    {move,{y,2},{x,0}}.
    {call_last,4,{f,6},3}. % loop/4
  {label,13}.
    {wait,{f,7}}.


{function, stop, 2, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2428/next-probe/mail_columns.erl",
                     22}]}.
    {func_info,{atom,mail_columns},{atom,stop},2}.
  {label,15}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
  {label,16}.
    {loop_rec,{f,19},{x,0}}.
    {bif,element,{f,17},[{integer,1},{x,0}],{x,1}}.
    {test,is_eq_exact,{f,17},[{x,1},{atom,trace}]}.
    remove_message.
    {move,{y,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2428/next-probe/mail_columns.erl",
                     25}]}.
    {call,2,{f,21}}. % log/2
    {move,{y,0},{x,1}}.
    {move,{y,1},{x,0}}.
    {call_last,2,{f,15},2}. % stop/2
  {label,17}.
    {test,is_tagged_tuple,{f,18},[{x,0},3,{atom,gone}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {test,is_eq_exact,{f,18},[{x,1},{y,1}]}.
    remove_message.
    {move,{atom,done},{x,0}}.
    {deallocate,2}.
    return.
  {label,18}.
    remove_message.
    {move,{y,0},{x,1}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2428/next-probe/mail_columns.erl",
                     29}]}.
    {call,2,{f,23}}. % update/2
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,15},1}. % stop/2
  {label,19}.
    {wait,{f,16}}.


{function, log, 2, 21}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2428/next-probe/mail_columns.erl",
                     32}]}.
    {func_info,{atom,mail_columns},{atom,log},2}.
  {label,21}.
    {'%',{var_info,{x,0},[{type,{t_tuple,1,false,#{}}}]}}.
    {allocate_heap,0,3,2}.
    {put_tuple2,{x,0},{list,[{atom,log},{x,0}]}}.
    {swap,{x,0},{x,1}}.
    send.
    {deallocate,0}.
    return.


{function, update, 2, 23}.
  {label,22}.
    {line,[{location,"artifacts/beam-local/part-2428/next-probe/mail_columns.erl",
                     33}]}.
    {func_info,{atom,mail_columns},{atom,update},2}.
  {label,23}.
    {test,is_tagged_tuple,{f,24},[{x,0},2,{atom,set}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    return.
  {label,24}.
    {move,{x,1},{x,0}}.
    return.


{function, module_info, 0, 26}.
  {label,25}.
    {line,[]}.
    {func_info,{atom,mail_columns},{atom,module_info},0}.
  {label,26}.
    {move,{atom,mail_columns},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 28}.
  {label,27}.
    {line,[]}.
    {func_info,{atom,mail_columns},{atom,module_info},1}.
  {label,28}.
    {move,{x,0},{x,1}}.
    {move,{atom,mail_columns},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
