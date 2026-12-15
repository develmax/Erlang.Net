{module, ref_queue}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{untrusted,2},{work,1}]}.

{attributes, []}.

{labels, 27}.


{function, work, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2386/next-probe/ref_queue.erl",
                     4}]}.
    {func_info,{atom,ref_queue},{atom,work},1}.
  {label,2}.
    {allocate,3,1}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {move,{x,0},{y,2}}.
    {call_ext,0,{extfunc,erlang,make_ref,0}}.
    {move,{x,0},{y,1}}.
    {call_ext,0,{extfunc,erlang,make_ref,0}}.
    {test_heap,4,1}.
    {put_tuple2,{x,1},{list,[{atom,st},nil,{integer,0}]}}.
    {move,{x,0},{y,0}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2386/next-probe/ref_queue.erl",
                     7}]}.
    {call,2,{f,8}}. % push/2
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[st]},
                                     2 => {t_cons,reference,nil},
                                     3 => {t_integer,{1,'+inf'}}}}}]}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {call,2,{f,8}}. % push/2
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[st]},
                                     2 => {t_cons,reference,nil},
                                     3 => {t_integer,{1,'+inf'}}}}}]}}.
    {select_val,{y,2},
                {f,6},
                {list,[{atom,head},{f,5},{atom,hit},{f,4},{atom,miss},{f,3}]}}.
  {label,3}.
    {move,{x,0},{x,1}}.
    {move,{atom,not_a_ref},{x,0}}.
    {call_last,2,{f,10},3}. % remove/2
  {label,4}.
    {move,{x,0},{x,1}}.
    {move,{y,1},{x,0}}.
    {call_last,2,{f,10},3}. % remove/2
  {label,5}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,10},3}. % remove/2
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2386/next-probe/ref_queue.erl",
                     8}]}.
    {case_end,{y,2}}.


{function, push, 2, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2386/next-probe/ref_queue.erl",
                     13}]}.
    {func_info,{atom,ref_queue},{atom,push},2}.
  {label,8}.
    {'%',{var_info,{x,0},[{type,reference}]}}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[st]},
                                     2 => {t_list,reference,nil},
                                     3 => {t_integer,{0,'+inf'}}}}}]}}.
    {test_heap,2,2}.
    {get_tuple_element,{x,1},1,{x,2}}.
    {get_tuple_element,{x,1},2,{x,3}}.
    {put_list,{x,0},{x,2},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2386/next-probe/ref_queue.erl",
                     14}]}.
    {gc_bif,'+',{f,0},4,[{tr,{x,3},{t_integer,{0,'+inf'}}},{integer,1}],{x,2}}.
    {test_heap,4,3}.
    {update_record,{atom,inplace},
                   3,
                   {tr,{x,1},
                       {t_tuple,3,true,
                                #{1 => {t_atom,[st]},
                                  2 => {t_list,reference,nil},
                                  3 => {t_integer,{0,'+inf'}}}}},
                   {x,0},
                   {list,[2,
                          {tr,{x,0},{t_cons,reference,nil}},
                          3,
                          {tr,{x,2},{t_integer,{1,'+inf'}}}]}}.
    return.


{function, remove, 2, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2386/next-probe/ref_queue.erl",
                     15}]}.
    {func_info,{atom,ref_queue},{atom,remove},2}.
  {label,10}.
    {'%',{var_info,{x,0},
                   [{type,{t_union,{t_atom,[not_a_ref]},
                                   none,none,none,none,reference}}]}}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[st]},
                                     2 => {t_cons,reference,nil},
                                     3 => {t_integer,{1,'+inf'}}}}}]}}.
    {get_tuple_element,{x,1},1,{x,2}}.
    {allocate,2,3}.
    {move,{x,1},{y,0}}.
    {'try',{y,1},{f,11}}.
    {move,{x,2},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2386/next-probe/ref_queue.erl",
                     17}]}.
    {call,2,{f,16}}. % delete/2
    {'%',{var_info,{x,0},[{type,{t_list,reference,nil}}]}}.
    {get_tuple_element,{y,0},2,{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2386/next-probe/ref_queue.erl",
                     18}]}.
    {gc_bif,'-',{f,0},2,[{tr,{x,1},{t_integer,{1,'+inf'}}},{integer,1}],{x,1}}.
    {test_heap,4,2}.
    {update_record,{atom,copy},
                   3,
                   {tr,{y,0},
                       {t_tuple,3,true,
                                #{1 => {t_atom,[st]},
                                  2 => {t_cons,reference,nil},
                                  3 => {t_integer,{1,'+inf'}}}}},
                   {x,0},
                   {list,[2,
                          {tr,{x,0},{t_list,reference,nil}},
                          3,
                          {tr,{x,1},{t_integer,{0,'+inf'}}}]}}.
    {line,[{location,"artifacts/beam-local/part-2386/next-probe/ref_queue.erl",
                     19}]}.
    {call,1,{f,14}}. % done/1
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[st]},
                                     2 => {t_list,reference,nil},
                                     3 => {t_integer,any}}}}]}}.
    {try_end,{y,1}}.
    {deallocate,2}.
    return.
  {label,11}.
    {try_case,{y,1}}.
    {test,is_eq_exact,
          {f,12},
          [{tr,{x,0},{t_atom,[error,exit,throw]}},{atom,throw}]}.
    {test,is_eq_exact,{f,12},[{x,1},{atom,missing}]}.
    {move,{y,0},{x,0}}.
    {deallocate,2}.
    return.
  {label,12}.
    {bif,raise,{f,0},[{x,2},{x,1}],{x,0}}.


{function, done, 1, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2386/next-probe/ref_queue.erl",
                     23}]}.
    {func_info,{atom,ref_queue},{atom,done},1}.
  {label,14}.
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,3,true,
                                   #{1 => {t_atom,[st]},
                                     2 => {t_list,reference,nil},
                                     3 => {t_integer,any}}}}]}}.
    return.


{function, delete, 2, 16}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2386/next-probe/ref_queue.erl",
                     24}]}.
    {func_info,{atom,ref_queue},{atom,delete},2}.
  {label,16}.
    {'%',{var_info,{x,0},
                   [{type,{t_union,{t_atom,[not_a_ref]},
                                   none,none,none,none,reference}}]}}.
    {'%',{var_info,{x,1},[{type,{t_list,reference,nil}}]}}.
    {test,is_nonempty_list,{f,18},[{x,1}]}.
    {get_list,{x,1},{x,2},{x,1}}.
    {test,is_eq_exact,
          {f,17},
          [{tr,{x,2},reference},
           {tr,{x,0},
               {t_union,{t_atom,[not_a_ref]},none,none,none,none,reference}}]}.
    {move,{x,1},{x,0}}.
    return.
  {label,17}.
    {allocate,1,3}.
    {move,{x,2},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2386/next-probe/ref_queue.erl",
                     26}]}.
    {call,2,{f,16}}. % delete/2
    {'%',{var_info,{x,0},[{type,{t_list,reference,nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,18}.
    {move,{atom,missing},{x,1}}.
    {move,nil,{x,2}}.
    {move,{atom,throw},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2386/next-probe/ref_queue.erl",
                     24}]}.
    {call_ext_only,3,{extfunc,erlang,raise,3}}.


{function, untrusted, 2, 20}.
  {label,19}.
    {line,[{location,"artifacts/beam-local/part-2386/next-probe/ref_queue.erl",
                     27}]}.
    {func_info,{atom,ref_queue},{atom,untrusted},2}.
  {label,20}.
    {test,is_nonempty_list,{f,22},[{x,1}]}.
    {get_list,{x,1},{x,2},{x,1}}.
    {test,is_eq_exact,{f,21},[{x,2},{x,0}]}.
    {move,{x,1},{x,0}}.
    return.
  {label,21}.
    {allocate,1,3}.
    {move,{x,2},{y,0}}.
    {line,[{location,"artifacts/beam-local/part-2386/next-probe/ref_queue.erl",
                     29}]}.
    {call,2,{f,20}}. % untrusted/2
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,22}.
    {test,is_nil,{f,19},[{x,1}]}.
    {move,{atom,missing},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2386/next-probe/ref_queue.erl",
                     27}]}.
    {call_ext_only,1,{extfunc,erlang,throw,1}}.


{function, module_info, 0, 24}.
  {label,23}.
    {line,[]}.
    {func_info,{atom,ref_queue},{atom,module_info},0}.
  {label,24}.
    {move,{atom,ref_queue},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 26}.
  {label,25}.
    {line,[]}.
    {func_info,{atom,ref_queue},{atom,module_info},1}.
  {label,26}.
    {move,{x,0},{x,1}}.
    {move,{atom,ref_queue},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
