{module, singleton_choice}.  %% version = 0

{exports, [{fields,2},{module_info,0},{module_info,1},{pair,2}]}.

{attributes, []}.

{labels, 18}.


{function, pair, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2422/next-probe/singleton_choice.erl",
                     3}]}.
    {func_info,{atom,singleton_choice},{atom,pair},2}.
  {label,2}.
    {test,is_tagged_tuple,{f,4},[{x,0},2,{atom,tag}]}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {test,is_nil,{f,3},[{x,1}]}.
    {test,is_integer,{f,3},[{x,2}]}.
    {test_heap,5,3}.
    {put_list,{x,2},nil,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,tag},{x,0}]}}.
    return.
  {label,3}.
    {test,is_nonempty_list,{f,4},[{x,2}]}.
    {get_list,{x,2},{x,3},{x,2}}.
    {test,is_nil,{f,4},[{x,2}]}.
    {test,is_eq_exact,{f,4},[{x,1},{atom,unwrap}]}.
    {test_heap,3,4}.
    {put_tuple2,{x,0},{list,[{atom,tag},{x,3}]}}.
    return.
  {label,4}.
    return.


{function, fields, 2, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2422/next-probe/singleton_choice.erl",
                     6}]}.
    {func_info,{atom,singleton_choice},{atom,fields},2}.
  {label,6}.
    {test,is_nonempty_list,{f,7},[{x,0}]}.
    {call_only,2,{f,15}}. % '-fields/2-lc$^0/1-0-'/2
  {label,7}.
    {test,is_tuple,{f,9},[{x,0}]}.
    {test,test_arity,{f,9},[{x,0},5]}.
    {get_tuple_element,{x,0},2,{x,2}}.
    {test,is_nil,{f,8},[{x,1}]}.
    {test,is_integer,{f,8},[{x,2}]}.
    {test_heap,8,3}.
    {put_list,{x,2},nil,{x,1}}.
    {update_record,{atom,copy},
                   5,
                   {tr,{x,0},{t_tuple,5,true,#{}}},
                   {x,0},
                   {list,[3,{tr,{x,1},{t_cons,{t_integer,any},nil}}]}}.
    return.
  {label,8}.
    {test,is_nonempty_list,{f,9},[{x,2}]}.
    {get_list,{x,2},{x,3},{x,2}}.
    {test,is_nil,{f,9},[{x,2}]}.
    {test,is_eq_exact,{f,9},[{x,1},{atom,unwrap}]}.
    {test,is_integer,{f,9},[{x,3}]}.
    {test_heap,6,4}.
    {update_record,{atom,reuse},
                   5,
                   {tr,{x,0},{t_tuple,5,true,#{}}},
                   {x,0},
                   {list,[3,{tr,{x,3},{t_integer,any}}]}}.
    return.
  {label,9}.
    return.


{function, module_info, 0, 11}.
  {label,10}.
    {line,[]}.
    {func_info,{atom,singleton_choice},{atom,module_info},0}.
  {label,11}.
    {move,{atom,singleton_choice},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 13}.
  {label,12}.
    {line,[]}.
    {func_info,{atom,singleton_choice},{atom,module_info},1}.
  {label,13}.
    {move,{x,0},{x,1}}.
    {move,{atom,singleton_choice},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-fields/2-lc$^0/1-0-', 2, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2422/next-probe/singleton_choice.erl",
                     8}]}.
    {func_info,{atom,singleton_choice},{atom,'-fields/2-lc$^0/1-0-'},2}.
  {label,15}.
    {test,is_nonempty_list,{f,16},[{x,0}]}.
    {allocate,2,2}.
    {move,{x,1},{y,1}}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call,2,{f,2}}. % pair/2
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{y,1}}.
    {trim,1,1}.
    {move,{x,2},{x,0}}.
    {call,2,{f,15}}. % '-fields/2-lc$^0/1-0-'/2
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,16}.
    {test,is_nil,{f,17},[{x,0}]}.
    return.
  {label,17}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
