{module, effect_pairs}.  %% version = 0

{exports, [{checked,4},
           {combine,4},
           {finish,2},
           {module_info,0},
           {module_info,1},
           {prepare,2},
           {seed,0}]}.

{attributes, []}.

{labels, 27}.


{function, combine, 4, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     3}]}.
    {func_info,{atom,effect_pairs},{atom,combine},4}.
  {label,2}.
    {allocate,6,4}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{x,3},{y,2}}.
    {move,{x,2},{y,3}}.
    {move,{x,1},{y,4}}.
    {move,{x,0},{y,5}}.
    {move,{atom,start},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     4}]}.
    {call_ext,2,{extfunc,effect_pairs,prepare,2}}.
    {move,{y,4},{x,1}}.
    {move,{x,0},{y,1}}.
    {move,{y,3},{x,2}}.
    {move,{atom,initial},{x,3}}.
    {move,{atom,beginning},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     5}]}.
    {call,4,{f,15}}. % update/4
    {move,{x,0},{y,0}}.
    {select_val,{y,1},{f,5},{list,[{atom,false},{f,4},{atom,true},{f,3}]}}.
  {label,3}.
    {move,{y,0},{y,1}}.
    {trim,1,5}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     11}]}.
    {call_ext,0,{extfunc,effect_pairs,seed,0}}.
    {move,{atom,a},{x,2}}.
    {move,{y,1},{x,3}}.
    {move,{y,4},{x,1}}.
    {init_yregs,{list,[{y,1}]}}.
    {call,4,{f,19}}. % build/4
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 => {t_tuple,3,true,#{3 => {t_atom,[a,b]}}},
                       2 => {t_cons,any,any}}}}]}}.
    {get_tuple_element,{x,0},1,{y,1}}.
    {move,{y,2},{x,2}}.
    {move,{y,3},{x,1}}.
    {move,{x,0},{y,3}}.
    {move,{y,0},{x,3}}.
    {move,{y,1},{y,2}}.
    {trim,2,3}.
    {move,{atom,next},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     12}]}.
    {call,4,{f,15}}. % update/4
    {get_tuple_element,{y,1},0,{x,1}}.
    {move,{y,2},{x,0}}.
    {move,{y,0},{y,2}}.
    {trim,2,1}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     13}]}.
    {call_ext,2,{extfunc,effect_pairs,finish,2}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{x,0},{y,0}]}}.
    {deallocate,1}.
    return.
  {label,4}.
    {move,{y,3},{x,2}}.
    {move,{y,4},{x,1}}.
    {move,{x,0},{x,3}}.
    {move,{y,2},{y,5}}.
    {trim,5,1}.
    {move,{atom,next},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     8}]}.
    {call,4,{f,15}}. % update/4
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{atom,skipped},{y,0}]}}.
    {deallocate,1}.
    return.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     6}]}.
    {case_end,{y,1}}.


{function, checked, 4, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     15}]}.
    {func_info,{atom,effect_pairs},{atom,checked},4}.
  {label,7}.
    {allocate,6,4}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{x,3},{y,2}}.
    {move,{x,2},{y,3}}.
    {move,{x,1},{y,4}}.
    {move,{x,0},{y,5}}.
    {move,{atom,start},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     16}]}.
    {call_ext,2,{extfunc,effect_pairs,prepare,2}}.
    {move,{y,4},{x,1}}.
    {move,{x,0},{y,1}}.
    {move,{y,3},{x,2}}.
    {move,{atom,initial},{x,3}}.
    {move,{atom,beginning},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     17}]}.
    {call,4,{f,15}}. % update/4
    {move,{x,0},{y,0}}.
    {select_val,{y,1},{f,11},{list,[{atom,false},{f,9},{atom,true},{f,8}]}}.
  {label,8}.
    {move,{y,0},{y,1}}.
    {trim,1,5}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     23}]}.
    {call_ext,0,{extfunc,effect_pairs,seed,0}}.
    {move,{atom,b},{x,2}}.
    {move,{y,1},{x,3}}.
    {move,{y,4},{x,1}}.
    {move,{y,0},{y,1}}.
    {trim,1,4}.
    {call,4,{f,19}}. % build/4
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 => {t_tuple,3,true,#{3 => {t_atom,[a,b]}}},
                       2 => {t_cons,any,any}}}}]}}.
    {move,{y,1},{x,2}}.
    {move,{y,2},{x,1}}.
    {move,{x,0},{y,2}}.
    {move,{y,0},{x,3}}.
    {trim,2,2}.
    {move,{atom,next},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     24}]}.
    {call,4,{f,15}}. % update/4
    {move,{atom,done},{x,1}}.
    {move,{y,1},{x,0}}.
    {move,{y,0},{y,1}}.
    {trim,1,1}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     25}]}.
    {call_ext,2,{extfunc,effect_pairs,finish,2}}.
    {test,is_eq_exact,{f,10},[{x,0},{atom,ok}]}.
    {test_heap,6,0}.
    {get_tuple_element,{y,0},0,{x,0}}.
    {get_tuple_element,{y,0},1,{x,1}}.
    {put_tuple2,{x,0},{list,[{atom,complete},{x,0}]}}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    {deallocate,1}.
    return.
  {label,9}.
    {move,{y,3},{x,2}}.
    {move,{y,4},{x,1}}.
    {move,{x,0},{x,3}}.
    {move,{y,2},{y,5}}.
    {trim,5,1}.
    {move,{atom,next},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     20}]}.
    {call,4,{f,15}}. % update/4
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{literal,{a,b}},{y,0}]}}.
    {deallocate,1}.
    return.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     25}]}.
    {badmatch,{x,0}}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     18}]}.
    {case_end,{y,1}}.


{function, prepare, 2, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     28}]}.
    {func_info,{atom,effect_pairs},{atom,prepare},2}.
  {label,13}.
    {test,is_eq_exact,{f,12},[{x,1},{atom,start}]}.
    return.


{function, update, 4, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     29}]}.
    {func_info,{atom,effect_pairs},{atom,update},4}.
  {label,15}.
    {'%',{var_info,{x,0},[{type,{t_atom,[beginning,next]}}]}}.
    {test_heap,4,4}.
    {put_tuple2,{x,1},{list,[{x,1},{x,2},{x,3}]}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, seed, 0, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     30}]}.
    {func_info,{atom,effect_pairs},{atom,seed},0}.
  {label,17}.
    {move,{integer,42},{x,0}}.
    return.


{function, build, 4, 19}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     31}]}.
    {func_info,{atom,effect_pairs},{atom,build},4}.
  {label,19}.
    {'%',{var_info,{x,2},[{type,{t_atom,[a,b]}}]}}.
    {test_heap,9,4}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    {put_list,{atom,done},{x,3},{x,1}}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, finish, 2, 21}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2385/next-probe/effect_pairs.erl",
                     32}]}.
    {func_info,{atom,effect_pairs},{atom,finish},2}.
  {label,21}.
    {test,is_eq_exact,{f,22},[{x,1},{atom,done}]}.
    {bif,get,{f,0},[{atom,reply}],{x,0}}.
    return.
  {label,22}.
    {move,{x,1},{x,0}}.
    return.


{function, module_info, 0, 24}.
  {label,23}.
    {line,[]}.
    {func_info,{atom,effect_pairs},{atom,module_info},0}.
  {label,24}.
    {move,{atom,effect_pairs},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 26}.
  {label,25}.
    {line,[]}.
    {func_info,{atom,effect_pairs},{atom,module_info},1}.
  {label,26}.
    {move,{x,0},{x,1}}.
    {move,{atom,effect_pairs},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
