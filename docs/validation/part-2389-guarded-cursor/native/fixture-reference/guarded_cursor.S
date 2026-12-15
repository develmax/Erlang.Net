{module, guarded_cursor}.  %% version = 0

{exports, [{finish,3},
           {module_info,0},
           {module_info,1},
           {next,1},
           {probe,2},
           {record,2},
           {run,2},
           {seed,0}]}.

{attributes, []}.

{labels, 37}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2388/varying-probe/guarded_cursor.erl",
                     5}]}.
    {func_info,{atom,guarded_cursor},{atom,run},2}.
  {label,2}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {line,[{location,"artifacts/beam-local/part-2388/varying-probe/guarded_cursor.erl",
                     6}]}.
    {call_ext,0,{extfunc,guarded_cursor,seed,0}}.
    {test,is_eq_exact,{f,3},[{x,0},{atom,offset}]}.
    {move,{literal,{state,1}},{x,0}}.
    {jump,{f,4}}.
  {label,3}.
    {move,{literal,{state,0}},{x,0}}.
  {label,4}.
    {test_heap,4,1}.
    {put_tuple2,{x,1},{list,[{atom,cfg},{atom,q},{y,0}]}}.
    {move,{y,1},{x,3}}.
    {move,{integer,0},{x,2}}.
    {swap,{x,0},{x,1}}.
    {call_last,4,{f,6},2}. % traverse/4


{function, traverse, 4, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2388/varying-probe/guarded_cursor.erl",
                     8}]}.
    {func_info,{atom,guarded_cursor},{atom,traverse},4}.
  {label,6}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[cfg]},
                                     2 => {t_atom,[q]}}}}]}}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_atom,[state]},
                                     2 => {t_integer,{0,1}}}}}]}}.
    {'%',{var_info,{x,2},[{type,{t_integer,{0,'+inf'}}}]}}.
    {test,is_eq_exact,{f,7},[{x,3},{atom,none}]}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{x,2},{atom,none}]}}.
    return.
  {label,7}.
    {get_tuple_element,{x,1},1,{x,4}}.
    {gc_bif,'+',
            {f,8},
            5,
            [{tr,{x,2},{t_integer,{0,'+inf'}}},{tr,{x,4},{t_integer,{0,1}}}],
            {x,4}}.
    {get_tuple_element,{x,0},2,{x,5}}.
    {test,is_ge,{f,8},[{tr,{x,4},{t_integer,{0,'+inf'}}},{x,5}]}.
    {test_heap,3,4}.
    {put_tuple2,{x,0},{list,[{x,2},{x,3}]}}.
    return.
  {label,8}.
    {allocate,4,4}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {move,{x,0},{y,3}}.
    {move,{x,3},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2388/varying-probe/guarded_cursor.erl",
                     12}]}.
    {call_ext,1,{extfunc,guarded_cursor,next,1}}.
    {test,is_tuple,{f,9},[{x,0}]}.
    {test,test_arity,{f,10},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{y,0}}.
    {move,{y,3},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2388/varying-probe/guarded_cursor.erl",
                     15}]}.
    {call,2,{f,16}}. % emit/2
    {line,[{location,"artifacts/beam-local/part-2388/varying-probe/guarded_cursor.erl",
                     16}]}.
    {gc_bif,'+',{f,0},0,[{tr,{y,1},{t_integer,{0,'+inf'}}},{integer,1}],{x,2}}.
    {move,{y,0},{x,3}}.
    {move,{y,2},{x,1}}.
    {move,{y,3},{x,0}}.
    {call_last,4,{f,6},4}. % traverse/4
  {label,9}.
    {test,is_eq_exact,{f,10},[{x,0},{atom,none}]}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{y,1},{atom,none}]}}.
    {deallocate,4}.
    return.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2388/varying-probe/guarded_cursor.erl",
                     12}]}.
    {case_end,{x,0}}.


{function, next, 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2388/varying-probe/guarded_cursor.erl",
                     18}]}.
    {func_info,{atom,guarded_cursor},{atom,next},1}.
  {label,12}.
    {test,is_nonempty_list,{f,13},[{x,0}]}.
    {test_heap,3,1}.
    {get_list,{x,0},{x,1},{x,0}}.
    {put_tuple2,{x,0},{list,[{x,1},{x,0}]}}.
    return.
  {label,13}.
    {test,is_nil,{f,14},[{x,0}]}.
    {move,{atom,none},{x,0}}.
    return.
  {label,14}.
    return.


{function, emit, 2, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2388/varying-probe/guarded_cursor.erl",
                     21}]}.
    {func_info,{atom,guarded_cursor},{atom,emit},2}.
  {label,16}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[cfg]},
                                     2 => {t_atom,[q]}}}}]}}.
    {move,{atom,q},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, finish, 3, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2388/varying-probe/guarded_cursor.erl",
                     22}]}.
    {func_info,{atom,guarded_cursor},{atom,finish},3}.
  {label,18}.
    {test,is_atom,{f,17},[{x,0}]}.
    {test,is_boolean,{f,17},[{x,1}]}.
    {call_only,3,{f,20}}. % decide/3


{function, decide, 3, 20}.
  {label,19}.
    {line,[{location,"artifacts/beam-local/part-2388/varying-probe/guarded_cursor.erl",
                     24}]}.
    {func_info,{atom,guarded_cursor},{atom,decide},3}.
  {label,20}.
    {'%',{var_info,{x,0},[{type,{t_atom,any}}]}}.
    {'%',{var_info,{x,1},[{type,{t_atom,[false,true]}}]}}.
    {allocate,3,3}.
    {move,{x,2},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {line,[{location,"artifacts/beam-local/part-2388/varying-probe/guarded_cursor.erl",
                     25}]}.
    {call_ext,2,{extfunc,guarded_cursor,record,2}}.
    {test,is_ne_exact,{f,22},[{y,1},{atom,true}]}.
    {move,{atom,start},{x,1}}.
    {init_yregs,{list,[{y,1}]}}.
    {move,{y,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2388/varying-probe/guarded_cursor.erl",
                     29}]}.
    {call_ext,2,{extfunc,guarded_cursor,probe,2}}.
    {select_val,{x,0},{f,24},{list,[{atom,false},{f,22},{atom,true},{f,21}]}}.
  {label,21}.
    {line,[{location,"artifacts/beam-local/part-2388/varying-probe/guarded_cursor.erl",
                     32}]}.
    {call_ext,0,{extfunc,guarded_cursor,seed,0}}.
    {move,{atom,ok},{x,2}}.
    {move,{y,0},{x,3}}.
    {move,{y,2},{x,1}}.
    {trim,2,1}.
    {call,4,{f,32}}. % pair/4
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 =>
                           {t_tuple,2,true,
                               #{1 => {t_atom,any},2 => {t_atom,[ok]}}},
                       2 => {t_cons,any,any}}}}]}}.
    {swap,{y,0},{x,0}}.
    {move,{atom,stop},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2388/varying-probe/guarded_cursor.erl",
                     33}]}.
    {call_ext,2,{extfunc,guarded_cursor,probe,2}}.
    {test,is_eq_exact,{f,23},[{x,0},{atom,ok}]}.
    {get_tuple_element,{y,0},1,{x,0}}.
    {deallocate,1}.
    return.
  {label,22}.
    {move,{y,0},{x,0}}.
    {deallocate,3}.
    return.
  {label,23}.
    {badmatch,{x,0}}.
  {label,24}.
    {line,[{location,"artifacts/beam-local/part-2388/varying-probe/guarded_cursor.erl",
                     29}]}.
    {case_end,{x,0}}.


{function, record, 2, 26}.
  {label,25}.
    {line,[{location,"artifacts/beam-local/part-2388/varying-probe/guarded_cursor.erl",
                     37}]}.
    {func_info,{atom,guarded_cursor},{atom,record},2}.
  {label,26}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, probe, 2, 28}.
  {label,27}.
    {line,[{location,"artifacts/beam-local/part-2388/varying-probe/guarded_cursor.erl",
                     38}]}.
    {func_info,{atom,guarded_cursor},{atom,probe},2}.
  {label,28}.
    {bif,get,{f,0},[{x,1}],{x,0}}.
    return.


{function, seed, 0, 30}.
  {label,29}.
    {line,[{location,"artifacts/beam-local/part-2388/varying-probe/guarded_cursor.erl",
                     39}]}.
    {func_info,{atom,guarded_cursor},{atom,seed},0}.
  {label,30}.
    {bif,get,{f,0},[{atom,seed}],{x,0}}.
    return.


{function, pair, 4, 32}.
  {label,31}.
    {line,[{location,"artifacts/beam-local/part-2388/varying-probe/guarded_cursor.erl",
                     40}]}.
    {func_info,{atom,guarded_cursor},{atom,pair},4}.
  {label,32}.
    {'%',{var_info,{x,1},[{type,{t_atom,any}}]}}.
    {'%',{var_info,{x,2},[{type,{t_atom,[ok]}}]}}.
    {test_heap,8,4}.
    {put_tuple2,{x,1},{list,[{x,1},{atom,ok}]}}.
    {put_list,{x,0},{x,3},{x,0}}.
    {put_tuple2,{x,0},{list,[{x,1},{x,0}]}}.
    return.


{function, module_info, 0, 34}.
  {label,33}.
    {line,[]}.
    {func_info,{atom,guarded_cursor},{atom,module_info},0}.
  {label,34}.
    {move,{atom,guarded_cursor},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 36}.
  {label,35}.
    {line,[]}.
    {func_info,{atom,guarded_cursor},{atom,module_info},1}.
  {label,36}.
    {move,{x,0},{x,1}}.
    {move,{atom,guarded_cursor},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
