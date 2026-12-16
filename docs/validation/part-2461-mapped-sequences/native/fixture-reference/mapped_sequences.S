{module, mapped_sequences}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,3}]}.

{attributes, []}.

{labels, 22}.


{function, run, 3, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2461/next-probe/mapped_sequences.erl",
                     3}]}.
    {func_info,{atom,mapped_sequences},{atom,run},3}.
  {label,2}.
    {test,is_tuple,{f,1},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,1},
                        {list,[2,{f,7},5,{f,3}]}}.
  {label,3}.
    {get_tuple_element,{x,0},0,{x,3}}.
    {get_tuple_element,{x,0},2,{x,4}}.
    {get_tuple_element,{x,0},3,{x,5}}.
    {get_tuple_element,{x,0},4,{x,6}}.
    {select_val,{x,3},{f,1},{list,[{atom,attr},{f,6},{atom,tree},{f,4}]}}.
  {label,4}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_eq_exact,{f,5},[{x,5},{atom,undefined}]}.
    {allocate,4,7}.
    {move,{x,4},{y,0}}.
    {move,{x,6},{y,1}}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {line,[{location,"artifacts/beam-local/part-2461/next-probe/mapped_sequences.erl",
                     6}]}.
    {call,3,{f,11}}. % wrap/3
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{}}}]}}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,13},0,0,{x,1},{list,[]}}.
    {'%',{var_info,{x,1},[{fun_type,{t_tuple,4,true,#{1 => {t_atom,[p]}}}}]}}.
    {move,{y,0},{x,4}}.
    {move,{y,3},{x,2}}.
    {move,{x,0},{y,0}}.
    {move,{y,2},{x,3}}.
    {move,{x,1},{x,0}}.
    {move,{x,4},{x,1}}.
    {call,4,{f,9}}. % apply_many/4
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,3,false,#{}},nil}}]}}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,11},0,0,{x,1},{list,[]}}.
    {'%',{var_info,{x,1},[{fun_type,{t_tuple,3,true,#{}}}]}}.
    {move,{y,1},{x,4}}.
    {move,{y,3},{x,2}}.
    {move,{x,0},{y,3}}.
    {move,{y,2},{x,3}}.
    {move,{x,1},{x,0}}.
    {move,{x,4},{x,1}}.
    {move,{y,0},{y,2}}.
    {trim,2,2}.
    {call,4,{f,9}}. % apply_many/4
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,3,false,#{}},nil}}]}}.
    {test_heap,10,1}.
    {put_tuple2,{x,1},{list,[{atom,args},{y,1}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,root},{x,0}]}}.
    {deallocate,2}.
    return.
  {label,5}.
    {allocate,5,7}.
    {move,{x,4},{y,0}}.
    {move,{x,5},{y,1}}.
    {move,{x,6},{y,2}}.
    {move,{x,2},{y,3}}.
    {move,{x,1},{y,4}}.
    {line,[{location,"artifacts/beam-local/part-2461/next-probe/mapped_sequences.erl",
                     8}]}.
    {call,3,{f,11}}. % wrap/3
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{}}}]}}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,13},0,0,{x,1},{list,[]}}.
    {'%',{var_info,{x,1},[{fun_type,{t_tuple,4,true,#{1 => {t_atom,[p]}}}}]}}.
    {move,{y,0},{x,4}}.
    {move,{y,4},{x,2}}.
    {move,{x,0},{y,0}}.
    {move,{y,3},{x,3}}.
    {move,{x,1},{x,0}}.
    {move,{x,4},{x,1}}.
    {call,4,{f,9}}. % apply_many/4
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,3,false,#{}},nil}}]}}.
    {move,{y,1},{x,3}}.
    {move,{y,4},{x,1}}.
    {move,{x,0},{y,1}}.
    {move,{y,3},{x,2}}.
    {move,{x,3},{x,0}}.
    {call,3,{f,13}}. % pack/3
    {'%',{var_info,{x,0},[{type,{t_tuple,4,true,#{1 => {t_atom,[p]}}}}]}}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,11},0,0,{x,1},{list,[]}}.
    {'%',{var_info,{x,1},[{fun_type,{t_tuple,3,true,#{}}}]}}.
    {move,{y,2},{x,4}}.
    {move,{y,4},{x,2}}.
    {move,{x,0},{y,4}}.
    {move,{y,3},{x,3}}.
    {move,{x,1},{x,0}}.
    {move,{x,4},{x,1}}.
    {move,{y,0},{y,3}}.
    {move,{y,1},{y,2}}.
    {trim,2,3}.
    {call,4,{f,9}}. % apply_many/4
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,3,false,#{}},nil}}]}}.
    {test_heap,12,1}.
    {put_list,{y,2},{x,0},{x,0}}.
    {put_tuple2,{x,1},{list,[{atom,args},{y,0}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {put_list,{y,1},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,root},{x,0}]}}.
    {deallocate,3}.
    return.
  {label,6}.
    {allocate,4,7}.
    {move,{x,4},{y,0}}.
    {move,{x,6},{y,1}}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {move,{x,5},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2461/next-probe/mapped_sequences.erl",
                     4}]}.
    {call,3,{f,11}}. % wrap/3
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{}}}]}}.
    {move,{y,1},{x,3}}.
    {move,{y,3},{x,1}}.
    {move,{x,0},{y,3}}.
    {move,{y,2},{x,2}}.
    {move,{y,0},{y,2}}.
    {trim,2,2}.
    {move,{x,3},{x,0}}.
    {call,3,{f,11}}. % wrap/3
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{}}}]}}.
    {test_heap,13,1}.
    {put_tuple2,{x,1},{list,[{atom,k},{y,0}]}}.
    {put_list,{x,1},nil,{x,1}}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{y,1},{x,0},{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,field},{x,1},{x,0}]}}.
    {deallocate,2}.
    return.
  {label,7}.
    {get_tuple_element,{x,0},0,{x,3}}.
    {test,is_eq_exact,{f,1},[{x,3},{atom,none}]}.
    {move,{atom,none},{x,0}}.
    return.


{function, apply_many, 4, 9}.
  {label,8}.
    {line,[{location,"artifacts/beam-local/part-2461/next-probe/mapped_sequences.erl",
                     10}]}.
    {func_info,{atom,mapped_sequences},{atom,apply_many},4}.
  {label,9}.
    {'%',{var_info,{x,0},[{type,{t_fun,3,any,{t_tuple,3,false,#{}}}}]}}.
    {swap,{x,0},{x,1}}.
    {call_only,4,{f,19}}. % '-apply_many/4-lc$^0/1-0-'/4


{function, wrap, 3, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2461/next-probe/mapped_sequences.erl",
                     11}]}.
    {func_info,{atom,mapped_sequences},{atom,wrap},3}.
  {label,11}.
    {allocate,3,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {move,{x,0},{x,1}}.
    {move,{atom,last},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,4,0}.
    {put_tuple2,{x,0},{list,[{y,2},{y,1},{y,0}]}}.
    {deallocate,3}.
    return.


{function, pack, 3, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2461/next-probe/mapped_sequences.erl",
                     12}]}.
    {func_info,{atom,mapped_sequences},{atom,pack},3}.
  {label,13}.
    {allocate,3,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {move,{x,0},{x,1}}.
    {move,{atom,last},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,5,0}.
    {put_tuple2,{x,0},{list,[{atom,p},{y,2},{y,1},{y,0}]}}.
    {deallocate,3}.
    return.


{function, module_info, 0, 15}.
  {label,14}.
    {line,[]}.
    {func_info,{atom,mapped_sequences},{atom,module_info},0}.
  {label,15}.
    {move,{atom,mapped_sequences},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 17}.
  {label,16}.
    {line,[]}.
    {func_info,{atom,mapped_sequences},{atom,module_info},1}.
  {label,17}.
    {move,{x,0},{x,1}}.
    {move,{atom,mapped_sequences},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-apply_many/4-lc$^0/1-0-', 4, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2461/next-probe/mapped_sequences.erl",
                     10}]}.
    {func_info,{atom,mapped_sequences},{atom,'-apply_many/4-lc$^0/1-0-'},4}.
  {label,19}.
    {'%',{var_info,{x,1},[{type,{t_fun,3,any,{t_tuple,3,false,#{}}}}]}}.
    {test,is_nonempty_list,{f,20},[{x,0}]}.
    {allocate,4,4}.
    {move,{x,3},{y,1}}.
    {move,{x,2},{y,2}}.
    {move,{x,1},{y,3}}.
    {get_list,{x,0},{x,0},{y,0}}.
    {swap,{x,3},{x,2}}.
    {swap,{x,1},{x,3}}.
    {call_fun2,{atom,safe},3,{tr,{x,3},{t_fun,3,any,{t_tuple,3,false,#{}}}}}.
    {'%',{var_info,{x,0},[{type,{t_tuple,3,false,#{}}}]}}.
    {move,{y,0},{x,4}}.
    {move,{y,2},{x,2}}.
    {move,{y,3},{x,1}}.
    {move,{x,0},{y,3}}.
    {move,{y,1},{x,3}}.
    {trim,3,1}.
    {move,{x,4},{x,0}}.
    {call,4,{f,19}}. % '-apply_many/4-lc$^0/1-0-'/4
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,3,false,#{}},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,20}.
    {test,is_nil,{f,21},[{x,0}]}.
    return.
  {label,21}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
