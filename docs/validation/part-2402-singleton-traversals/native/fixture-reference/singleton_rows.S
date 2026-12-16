{module, singleton_rows}.  %% version = 0

{exports, [{collect,2},{module_info,0},{module_info,1},{pairs,0}]}.

{attributes, []}.

{labels, 34}.


{function, pairs, 0, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2401/next-probe/singleton_rows.erl",
                     3}]}.
    {func_info,{atom,singleton_rows},{atom,pairs},0}.
  {label,2}.
    {move,{literal,[start,{rows,[{x,[a,b]},bad,{y,[c,d]}]}]},{x,0}}.
    return.


{function, collect, 2, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2401/next-probe/singleton_rows.erl",
                     4}]}.
    {func_info,{atom,singleton_rows},{atom,collect},2}.
  {label,4}.
    {test,is_nonempty_list,{f,5},[{x,0}]}.
    {get_tl,{x,0},{x,2}}.
    {test,is_nonempty_list,{f,5},[{x,2}]}.
    {get_tl,{x,2},{x,2}}.
    {test,is_nil,{f,5},[{x,2}]}.
    {allocate,1,2}.
    {init_yregs,{list,[{y,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2401/next-probe/singleton_rows.erl",
                     5}]}.
    {call,2,{f,31}}. % '-collect/2-lc$^0/1-2-'/2
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {get_list,{x,0},{y,0},{x,1}}.
    {test,is_nonempty_list,{f,6},[{x,1}]}.
    {get_list,{x,1},{x,2},{x,1}}.
    {test,is_nil,{f,6},[{tr,{x,1},{t_list,any,nil}}]}.
    {move,{x,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2401/next-probe/singleton_rows.erl",
                     6}]}.
    {call,1,{f,26}}. % '-collect/2-lc$^1/1-3-'/1
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{y,0},{x,0}]}}.
    {deallocate,1}.
    return.
  {label,5}.
    {swap,{x,0},{x,1}}.
    {call_only,2,{f,12}}. % '-collect/2-lc$^3/1-0-'/2
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2401/next-probe/singleton_rows.erl",
                     5}]}.
    {badmatch,{x,0}}.


{function, module_info, 0, 8}.
  {label,7}.
    {line,[]}.
    {func_info,{atom,singleton_rows},{atom,module_info},0}.
  {label,8}.
    {move,{atom,singleton_rows},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,singleton_rows},{atom,module_info},1}.
  {label,10}.
    {move,{x,0},{x,1}}.
    {move,{atom,singleton_rows},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-collect/2-lc$^3/1-0-', 2, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2401/next-probe/singleton_rows.erl",
                     9}]}.
    {func_info,{atom,singleton_rows},{atom,'-collect/2-lc$^3/1-0-'},2}.
  {label,12}.
    {test,is_nonempty_list,{f,15},[{x,0}]}.
    {get_list,{x,0},{x,2},{x,0}}.
    {test,is_tuple,{f,14},[{x,2}]}.
    {test,test_arity,{f,14},[{x,2},2]}.
    {allocate,3,3}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{y,2}}.
    {get_tuple_element,{x,2},0,{x,0}}.
    {get_tuple_element,{x,2},1,{y,0}}.
    {move,{atom,pairs},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2401/next-probe/singleton_rows.erl",
                     10}]}.
    {apply,0}.
    {test,is_nonempty_list,{f,13},[{x,0}]}.
    {get_tl,{x,0},{x,1}}.
    {move,{y,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2401/next-probe/singleton_rows.erl",
                     11}]}.
    {call_ext,2,{extfunc,orddict,fetch,2}}.
    {move,{y,0},{x,3}}.
    {move,{y,1},{x,2}}.
    {move,{y,2},{x,1}}.
    {call_last,4,{f,18},3}. % '-collect/2-lc$^5/1-1-'/4
  {label,13}.
    {move,{y,2},{x,1}}.
    {move,{y,1},{x,0}}.
    {call_last,2,{f,12},3}. % '-collect/2-lc$^3/1-0-'/2
  {label,14}.
    {call_only,2,{f,12}}. % '-collect/2-lc$^3/1-0-'/2
  {label,15}.
    {test,is_nil,{f,16},[{x,0}]}.
    return.
  {label,16}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {line,[{location,"artifacts/beam-local/part-2401/next-probe/singleton_rows.erl",
                     9}]}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-collect/2-lc$^5/1-1-', 4, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2401/next-probe/singleton_rows.erl",
                     11}]}.
    {func_info,{atom,singleton_rows},{atom,'-collect/2-lc$^5/1-1-'},4}.
  {label,18}.
    {test,is_nonempty_list,{f,21},[{x,0}]}.
    {get_list,{x,0},{x,4},{x,0}}.
    {test,is_tuple,{f,20},[{x,4}]}.
    {test,test_arity,{f,20},[{x,4},2]}.
    {allocate_heap,6,{alloc,[{words,1},{floats,0},{funs,1}]},5}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,0},{y,2}}.
    {move,{x,3},{y,3}}.
    {move,{x,2},{y,4}}.
    {move,{x,1},{y,5}}.
    {get_tuple_element,{x,4},0,{y,1}}.
    {make_fun3,{f,24},0,0,{x,0},{list,[{x,3}]}}.
    {'%',{var_info,{x,0},[{fun_type,{t_atom,[false,true]}}]}}.
    {get_tuple_element,{x,4},1,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2401/next-probe/singleton_rows.erl",
                     13}]}.
    {call_ext,2,{extfunc,lists,filter,2}}.
    {move,{x,0},{y,0}}.
    {test,is_nonempty_list,{f,19},[{x,0}]}.
    {move,{y,3},{x,3}}.
    {move,{y,4},{x,2}}.
    {move,{y,5},{x,1}}.
    {move,{y,2},{x,0}}.
    {move,{y,0},{y,5}}.
    {move,{y,1},{y,4}}.
    {trim,4,2}.
    {line,[{location,"artifacts/beam-local/part-2401/next-probe/singleton_rows.erl",
                     11}]}.
    {call,4,{f,18}}. % '-collect/2-lc$^5/1-1-'/4
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{2 => {t_cons,any,nil}}},
                                  nil}}]}}.
    {test_heap,5,1}.
    {put_tuple2,{x,1},{list,[{y,0},{y,1}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,2}.
    return.
  {label,19}.
    {move,{y,3},{x,3}}.
    {move,{y,4},{x,2}}.
    {move,{y,5},{x,1}}.
    {move,{y,2},{x,0}}.
    {call_last,4,{f,18},6}. % '-collect/2-lc$^5/1-1-'/4
  {label,20}.
    {call_only,4,{f,18}}. % '-collect/2-lc$^5/1-1-'/4
  {label,21}.
    {test,is_nil,{f,22},[{x,0}]}.
    {move,{x,2},{x,0}}.
    {call_only,2,{f,12}}. % '-collect/2-lc$^3/1-0-'/2
  {label,22}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-collect/2-fun-2-', 2, 24}.
  {label,23}.
    {line,[{location,"artifacts/beam-local/part-2401/next-probe/singleton_rows.erl",
                     12}]}.
    {func_info,{atom,singleton_rows},{atom,'-collect/2-fun-2-'},2}.
  {label,24}.
    {move,{x,1},{x,2}}.
    {move,{integer,1},{x,1}}.
    {call_ext_only,3,{extfunc,lists,keymember,3}}.


{function, '-collect/2-lc$^1/1-3-', 1, 26}.
  {label,25}.
    {line,[{location,"artifacts/beam-local/part-2401/next-probe/singleton_rows.erl",
                     6}]}.
    {func_info,{atom,singleton_rows},{atom,'-collect/2-lc$^1/1-3-'},1}.
  {label,26}.
    {test,is_nonempty_list,{f,28},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tuple,{f,27},[{x,1}]}.
    {test,test_arity,{f,27},[{x,1},2]}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {call,1,{f,26}}. % '-collect/2-lc$^1/1-3-'/1
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test_heap,2,1}.
    {get_tuple_element,{y,0},1,{x,1}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,27}.
    {call_only,1,{f,26}}. % '-collect/2-lc$^1/1-3-'/1
  {label,28}.
    {test,is_nil,{f,29},[{x,0}]}.
    return.
  {label,29}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-collect/2-lc$^0/1-2-', 2, 31}.
  {label,30}.
    {line,[{location,"artifacts/beam-local/part-2401/next-probe/singleton_rows.erl",
                     5}]}.
    {func_info,{atom,singleton_rows},{atom,'-collect/2-lc$^0/1-2-'},2}.
  {label,31}.
    {test,is_nonempty_list,{f,32},[{x,0}]}.
    {allocate,2,2}.
    {move,{x,1},{y,1}}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call_ext,2,{extfunc,orddict,fetch,2}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{y,1}}.
    {trim,1,1}.
    {move,{x,2},{x,0}}.
    {call,2,{f,31}}. % '-collect/2-lc$^0/1-2-'/2
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,32}.
    {test,is_nil,{f,33},[{x,0}]}.
    return.
  {label,33}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
