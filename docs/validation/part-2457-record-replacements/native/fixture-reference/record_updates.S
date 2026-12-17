{module, record_updates}.  %% version = 0

{exports, [{convert,1},{module_info,0},{module_info,1},{run,1},{set,3}]}.

{attributes, []}.

{labels, 21}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2457/next-probe-two/record_updates.erl",
                     5}]}.
    {func_info,{atom,record_updates},{atom,run},1}.
  {label,2}.
    {test,is_tagged_tuple,{f,4},[{x,0},4,{atom,item}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {test,is_nil,{f,4},[{x,1}]}.
    {get_tuple_element,{x,0},2,{x,1}}.
    {test,is_atom,{f,4},[{x,1}]}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2457/next-probe-two/record_updates.erl",
                     6}]}.
    {call,1,{f,14}}. % lookup/1
    {test,is_tuple,{f,3},[{x,0}]}.
    {test,is_tagged_tuple,
          {f,5},
          [{tr,{x,0},{t_tuple,0,false,#{}}},2,{atom,put}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {test,is_atom,{f,5},[{x,1}]}.
    {test_heap,5,2}.
    {update_record,{atom,copy},
                   4,
                   {tr,{y,0},
                       {t_tuple,4,true,#{1 => {t_atom,[item]},2 => nil}}},
                   {x,0},
                   {list,[2,{tr,{x,1},{t_atom,any}}]}}.
    {deallocate,1}.
    return.
  {label,3}.
    {test,is_eq_exact,{f,5},[{x,0},{atom,skip}]}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,4}.
    return.
  {label,5}.
    {case_end,{x,0}}.


{function, set, 3, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2457/next-probe-two/record_updates.erl",
                     11}]}.
    {func_info,{atom,record_updates},{atom,set},3}.
  {label,7}.
    {test,is_tagged_tuple,{f,6},[{x,0},4,{atom,container}]}.
    {get_tuple_element,{x,0},2,{x,3}}.
    {test,is_tagged_tuple,{f,6},[{x,3},4,{atom,item}]}.
    {allocate_heap,2,{alloc,[{words,1},{floats,0},{funs,1}]},4}.
    {move,{x,3},{y,0}}.
    {move,{x,0},{y,1}}.
    {make_fun3,{f,20},0,0,{x,0},{list,[{x,2}]}}.
    {get_tuple_element,{x,3},2,{x,2}}.
    {swap,{x,1},{x,2}}.
    {line,[{location,"artifacts/beam-local/part-2457/next-probe-two/record_updates.erl",
                     13}]}.
    {call_ext,3,{extfunc,lists,zipwith,3}}.
    {test_heap,10,1}.
    {update_record,{atom,reuse},
                   4,
                   {tr,{y,0},{t_tuple,4,true,#{1 => {t_atom,[item]}}}},
                   {x,0},
                   {list,[3,{tr,{x,0},{t_list,any,nil}}]}}.
    {update_record,
        {atom,reuse},
        4,
        {tr,{y,1},{t_tuple,4,true,#{1 => {t_atom,[container]}}}},
        {x,0},
        {list,
            [3,
             {tr,{x,0},
                 {t_tuple,4,true,
                     #{1 => {t_atom,[item]},3 => {t_list,any,nil}}}}]}}.
    {deallocate,2}.
    return.


{function, convert, 1, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2457/next-probe-two/record_updates.erl",
                     14}]}.
    {func_info,{atom,record_updates},{atom,convert},1}.
  {label,9}.
    {test,is_tagged_tuple,{f,11},[{x,0},4,{atom,item}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {test,is_nil,{f,11},[{x,1}]}.
    {get_tuple_element,{x,0},2,{x,1}}.
    {test,is_atom,{f,11},[{x,1}]}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2457/next-probe-two/record_updates.erl",
                     15}]}.
    {call,1,{f,14}}. % lookup/1
    {test,is_tuple,{f,10},[{x,0}]}.
    {test,is_tagged_tuple,
          {f,12},
          [{tr,{x,0},{t_tuple,0,false,#{}}},2,{atom,put}]}.
    {test_heap,5,1}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {update_record,{atom,reuse},
                   4,
                   {tr,{y,0},
                       {t_tuple,4,true,#{1 => {t_atom,[item]},2 => nil}}},
                   {x,0},
                   {list,[2,{x,0}]}}.
    {deallocate,1}.
    return.
  {label,10}.
    {test,is_eq_exact,{f,12},[{x,0},{atom,skip}]}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,11}.
    return.
  {label,12}.
    {case_end,{x,0}}.


{function, lookup, 1, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2457/next-probe-two/record_updates.erl",
                     20}]}.
    {func_info,{atom,record_updates},{atom,lookup},1}.
  {label,14}.
    {'%',{var_info,{x,0},[{type,{t_atom,any}}]}}.
    {bif,get,{f,0},[{tr,{x,0},{t_atom,any}}],{x,0}}.
    return.


{function, module_info, 0, 16}.
  {label,15}.
    {line,[]}.
    {func_info,{atom,record_updates},{atom,module_info},0}.
  {label,16}.
    {move,{atom,record_updates},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 18}.
  {label,17}.
    {line,[]}.
    {func_info,{atom,record_updates},{atom,module_info},1}.
  {label,18}.
    {move,{x,0},{x,1}}.
    {move,{atom,record_updates},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-set/3-fun-0-', 3, 20}.
  {label,19}.
    {line,[{location,"artifacts/beam-local/part-2457/next-probe-two/record_updates.erl",
                     12}]}.
    {func_info,{atom,record_updates},{atom,'-set/3-fun-0-'},3}.
  {label,20}.
    {allocate,0,3}.
    {call_fun,2}.
    {deallocate,0}.
    return.
