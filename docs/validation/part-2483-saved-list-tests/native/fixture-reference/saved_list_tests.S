{module, saved_list_tests}.  %% version = 0

{exports, [{changed,2},{module_info,0},{module_info,1},{run,2}]}.

{attributes, []}.

{labels, 23}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2483/next-probe/saved_list_tests.erl",
                     4}]}.
    {func_info,{atom,saved_list_tests},{atom,run},2}.
  {label,2}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{x,0}}.
    {move,{atom,started},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2483/next-probe/saved_list_tests.erl",
                     5}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,1},{x,0}}.
    {init_yregs,{list,[{y,1}]}}.
    {line,[{location,"artifacts/beam-local/part-2483/next-probe/saved_list_tests.erl",
                     6}]}.
    {call,1,{f,19}}. % '-run/2-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {move,{x,0},{y,1}}.
    {test,is_nil,
          {f,3},
          [{tr,{x,0},{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},nil}}]}.
    {move,{atom,none},{x,0}}.
    {deallocate,2}.
    return.
  {label,3}.
    {move,{atom,used},{x,1}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2483/next-probe/saved_list_tests.erl",
                     9}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,0},{x,1}}.
    {move,{y,1},{x,0}}.
    {call_last,2,{f,8},2}. % finish/2


{function, changed, 2, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2483/next-probe/saved_list_tests.erl",
                     11}]}.
    {func_info,{atom,saved_list_tests},{atom,changed},2}.
  {label,5}.
    {allocate,2,2}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,1},{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2483/next-probe/saved_list_tests.erl",
                     12}]}.
    {call,1,{f,14}}. % '-changed/2-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {move,{x,0},{y,0}}.
    {move,{y,1},{x,0}}.
    {move,{atom,used},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2483/next-probe/saved_list_tests.erl",
                     13}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test,is_nil,
          {f,6},
          [{tr,{y,0},{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},nil}}]}.
    {move,{atom,none},{x,0}}.
    {deallocate,2}.
    return.
  {label,6}.
    {move,{y,1},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,8},2}. % finish/2


{function, finish, 2, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2483/next-probe/saved_list_tests.erl",
                     15}]}.
    {func_info,{atom,saved_list_tests},{atom,finish},2}.
  {label,8}.
    {'%',{var_info,{x,0},
                   [{type,{t_cons,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,1},{x,0}]}}.
    return.


{function, module_info, 0, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,saved_list_tests},{atom,module_info},0}.
  {label,10}.
    {move,{atom,saved_list_tests},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,saved_list_tests},{atom,module_info},1}.
  {label,12}.
    {move,{x,0},{x,1}}.
    {move,{atom,saved_list_tests},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-changed/2-lc$^0/1-0-', 1, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2483/next-probe/saved_list_tests.erl",
                     12}]}.
    {func_info,{atom,saved_list_tests},{atom,'-changed/2-lc$^0/1-0-'},1}.
  {label,14}.
    {test,is_nonempty_list,{f,16},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tagged_tuple,{f,15},[{x,1},2,{atom,item}]}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {call,1,{f,14}}. % '-changed/2-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,15}.
    {call_only,1,{f,14}}. % '-changed/2-lc$^0/1-0-'/1
  {label,16}.
    {test,is_nil,{f,17},[{x,0}]}.
    return.
  {label,17}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-run/2-lc$^0/1-0-', 1, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2483/next-probe/saved_list_tests.erl",
                     6}]}.
    {func_info,{atom,saved_list_tests},{atom,'-run/2-lc$^0/1-0-'},1}.
  {label,19}.
    {test,is_nonempty_list,{f,21},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tagged_tuple,{f,20},[{x,1},2,{atom,item}]}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {call,1,{f,19}}. % '-run/2-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[item]}}},
                                  nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,20}.
    {call_only,1,{f,19}}. % '-run/2-lc$^0/1-0-'/1
  {label,21}.
    {test,is_nil,{f,22},[{x,0}]}.
    return.
  {label,22}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
