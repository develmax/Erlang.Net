{module, mailbox_paths}.  %% version = 0

{exports, [{any,1},{finish,1},{module_info,0},{module_info,1},{watch,1}]}.

{attributes, []}.

{labels, 30}.


{function, watch, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2364/mailbox_paths.erl",3}]}.
    {func_info,{atom,mailbox_paths},{atom,watch},1}.
  {label,2}.
    {test,is_port,{f,1},[{x,0}]}.
    {call_only,1,{f,4}}. % read_answer/1


{function, read_answer, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2364/mailbox_paths.erl",4}]}.
    {func_info,{atom,mailbox_paths},{atom,read_answer},1}.
  {label,4}.
    {'%',{var_info,{x,0},[{type,port}]}}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
  {label,5}.
    {loop_rec,{f,9},{x,0}}.
    {test,is_tuple,{f,8},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,8},
                        {list,[2,{f,7},3,{f,6}]}}.
  {label,6}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_eq_exact,{f,8},[{x,1},{atom,gone}]}.
    {test,is_eq_exact,{f,8},[{x,0},{tr,{y,0},port}]}.
    remove_message.
    {move,{literal,{failed,down}},{x,0}}.
    {deallocate,1}.
    return.
  {label,7}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_tagged_tuple,{f,8},[{x,0},2,{atom,packet}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_nonempty_list,{f,8},[{x,0}]}.
    {get_list,{x,0},{x,2},{x,0}}.
    {test,is_eq_exact,{f,8},[{x,1},{tr,{y,0},port}]}.
    {move,{x,0},{x,1}}.
    {move,{x,2},{x,0}}.
    remove_message.
    {call_last,2,{f,18},1}. % convert/2
  {label,8}.
    {loop_rec_end,{f,5}}.
  {label,9}.
    {wait,{f,5}}.


{function, any, 1, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2364/mailbox_paths.erl",9}]}.
    {func_info,{atom,mailbox_paths},{atom,any},1}.
  {label,11}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
  {label,12}.
    {loop_rec,{f,16},{x,0}}.
    {test,is_tuple,{f,15},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,15},
                        {list,[2,{f,14},3,{f,13}]}}.
  {label,13}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_eq_exact,{f,15},[{x,1},{atom,gone}]}.
    {test,is_eq_exact,{f,15},[{x,0},{y,0}]}.
    remove_message.
    {move,{literal,{failed,down}},{x,0}}.
    {deallocate,1}.
    return.
  {label,14}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_tagged_tuple,{f,15},[{x,0},2,{atom,packet}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_nonempty_list,{f,15},[{x,0}]}.
    {get_list,{x,0},{x,2},{x,0}}.
    {test,is_eq_exact,{f,15},[{x,1},{y,0}]}.
    {move,{x,0},{x,1}}.
    {move,{x,2},{x,0}}.
    remove_message.
    {call_last,2,{f,18},1}. % convert/2
  {label,15}.
    {loop_rec_end,{f,12}}.
  {label,16}.
    {wait,{f,12}}.


{function, convert, 2, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2364/mailbox_paths.erl",14}]}.
    {func_info,{atom,mailbox_paths},{atom,convert},2}.
  {label,18}.
    {test_heap,4,2}.
    {put_tuple2,{x,0},{list,[{atom,item},{x,0},{x,1}]}}.
    return.


{function, finish, 1, 20}.
  {label,19}.
    {line,[{location,"artifacts/beam-local/part-2364/mailbox_paths.erl",15}]}.
    {func_info,{atom,mailbox_paths},{atom,finish},1}.
  {label,20}.
    {allocate,2,1}.
    {move,{x,0},{y,0}}.
    {'try',{y,1},{f,21}}.
    {line,[{location,"artifacts/beam-local/part-2364/mailbox_paths.erl",16}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {try_end,{y,1}}.
    {jump,{f,22}}.
  {label,21}.
    {try_case,{y,1}}.
    {test,is_eq_exact,
          {f,25},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,error}]}.
  {label,22}.
    {loop_rec,{f,24},{x,0}}.
    {test,is_tagged_tuple,{f,23},[{x,0},3,{atom,gone}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_eq_exact,{f,23},[{x,0},{y,0}]}.
    remove_message.
    {move,{atom,consumed},{x,0}}.
    {deallocate,2}.
    return.
  {label,23}.
    {loop_rec_end,{f,22}}.
  {label,24}.
    timeout.
    {move,{atom,missing},{x,0}}.
    {deallocate,2}.
    return.
  {label,25}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.


{function, module_info, 0, 27}.
  {label,26}.
    {line,[]}.
    {func_info,{atom,mailbox_paths},{atom,module_info},0}.
  {label,27}.
    {move,{atom,mailbox_paths},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 29}.
  {label,28}.
    {line,[]}.
    {func_info,{atom,mailbox_paths},{atom,module_info},1}.
  {label,29}.
    {move,{x,0},{x,1}}.
    {move,{atom,mailbox_paths},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
