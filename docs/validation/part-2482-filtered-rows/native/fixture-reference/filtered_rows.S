{module, filtered_rows}.  %% version = 0

{exports, [{guarded,1},
           {keep,1},
           {module_info,0},
           {module_info,1},
           {read,1},
           {run,1}]}.

{attributes, []}.

{labels, 35}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2482/filtered-probe/filtered_rows.erl",
                     4}]}.
    {func_info,{atom,filtered_rows},{atom,run},1}.
  {label,2}.
    {call_only,1,{f,31}}. % '-run/1-lc$^0/1-0-'/1


{function, read, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2482/filtered-probe/filtered_rows.erl",
                     5}]}.
    {func_info,{atom,filtered_rows},{atom,read},1}.
  {label,4}.
    {call_only,1,{f,26}}. % '-read/1-lc$^0/1-0-'/1


{function, keep, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2482/filtered-probe/filtered_rows.erl",
                     6}]}.
    {func_info,{atom,filtered_rows},{atom,keep},1}.
  {label,6}.
    {move,{x,0},{x,1}}.
    {call_only,2,{f,21}}. % '-keep/1-lc$^0/1-0-'/2


{function, guarded, 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2482/filtered-probe/filtered_rows.erl",
                     7}]}.
    {func_info,{atom,filtered_rows},{atom,guarded},1}.
  {label,8}.
    {call_only,1,{f,16}}. % '-guarded/1-lc$^0/1-0-'/1


{function, copy, 2, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2482/filtered-probe/filtered_rows.erl",
                     8}]}.
    {func_info,{atom,filtered_rows},{atom,copy},2}.
  {label,10}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,1},{x,0}]}}.
    return.


{function, module_info, 0, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,filtered_rows},{atom,module_info},0}.
  {label,12}.
    {move,{atom,filtered_rows},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 14}.
  {label,13}.
    {line,[]}.
    {func_info,{atom,filtered_rows},{atom,module_info},1}.
  {label,14}.
    {move,{x,0},{x,1}}.
    {move,{atom,filtered_rows},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-guarded/1-lc$^0/1-0-', 1, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2482/filtered-probe/filtered_rows.erl",
                     7}]}.
    {func_info,{atom,filtered_rows},{atom,'-guarded/1-lc$^0/1-0-'},1}.
  {label,16}.
    {test,is_nonempty_list,{f,18},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tagged_tuple,{f,17},[{x,1},3,{atom,row}]}.
    {get_tuple_element,{x,1},2,{x,1}}.
    {test,is_integer,{f,17},[{x,1}]}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {call,1,{f,16}}. % '-guarded/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,{t_list,{t_integer,any},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,17}.
    {call_only,1,{f,16}}. % '-guarded/1-lc$^0/1-0-'/1
  {label,18}.
    {test,is_nil,{f,19},[{x,0}]}.
    return.
  {label,19}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-keep/1-lc$^0/1-0-', 2, 21}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2482/filtered-probe/filtered_rows.erl",
                     6}]}.
    {func_info,{atom,filtered_rows},{atom,'-keep/1-lc$^0/1-0-'},2}.
  {label,21}.
    {test,is_nonempty_list,{f,23},[{x,0}]}.
    {get_list,{x,0},{x,2},{x,0}}.
    {test,is_tagged_tuple,{f,22},[{x,2},3,{atom,row}]}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {call,2,{f,21}}. % '-keep/1-lc$^0/1-0-'/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_list,
                     {t_tuple,2,true,
                         #{1 => {t_tuple,3,true,#{1 => {t_atom,[row]}}}}},
                     nil}}]}}.
    {test_heap,5,1}.
    {put_tuple2,{x,1},{list,[{y,0},{y,1}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,2}.
    return.
  {label,22}.
    {call_only,2,{f,21}}. % '-keep/1-lc$^0/1-0-'/2
  {label,23}.
    {test,is_nil,{f,24},[{x,0}]}.
    return.
  {label,24}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-read/1-lc$^0/1-0-', 1, 26}.
  {label,25}.
    {line,[{location,"artifacts/beam-local/part-2482/filtered-probe/filtered_rows.erl",
                     5}]}.
    {func_info,{atom,filtered_rows},{atom,'-read/1-lc$^0/1-0-'},1}.
  {label,26}.
    {test,is_nonempty_list,{f,28},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tuple,{f,27},[{x,1}]}.
    {test,test_arity,{f,27},[{x,1},2]}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {get_tuple_element,{x,1},0,{x,0}}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {call,2,{f,10}}. % copy/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {swap,{y,0},{x,0}}.
    {call,1,{f,26}}. % '-read/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,2,true,#{}},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,27}.
    {call_only,1,{f,26}}. % '-read/1-lc$^0/1-0-'/1
  {label,28}.
    {test,is_nil,{f,29},[{x,0}]}.
    return.
  {label,29}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-run/1-lc$^0/1-0-', 1, 31}.
  {label,30}.
    {line,[{location,"artifacts/beam-local/part-2482/filtered-probe/filtered_rows.erl",
                     4}]}.
    {func_info,{atom,filtered_rows},{atom,'-run/1-lc$^0/1-0-'},1}.
  {label,31}.
    {test,is_nonempty_list,{f,33},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tagged_tuple,{f,32},[{x,1},3,{atom,row}]}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {call,1,{f,31}}. % '-run/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,3,true,#{1 => {t_atom,[row]}}},
                                  nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,32}.
    {call_only,1,{f,31}}. % '-run/1-lc$^0/1-0-'/1
  {label,33}.
    {test,is_nil,{f,34},[{x,0}]}.
    return.
  {label,34}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
