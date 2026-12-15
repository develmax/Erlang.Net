{module, flag_pair}.  %% version = 0

{exports, [{go,1},{module_info,0},{module_info,1},{unsafe,2}]}.

{attributes, []}.

{labels, 25}.


{function, go, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2363/flag_pair.erl",3}]}.
    {func_info,{atom,flag_pair},{atom,go},1}.
  {label,2}.
    {test,is_list,{f,1},[{x,0}]}.
    {call_only,1,{f,4}}. % decode/1


{function, decode, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2363/flag_pair.erl",4}]}.
    {func_info,{atom,flag_pair},{atom,decode},1}.
  {label,4}.
    {'%',{var_info,{x,0},[{type,{t_list,any,any}}]}}.
    {allocate,0,1}.
    {move,{literal,{0,[]}},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2363/flag_pair.erl",5}]}.
    {call,2,{f,7}}. % fold/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_tuple,2,true,
                     #{1 =>
                           {t_union,
                               {t_atom,[bad]},
                               none,
                               {t_integer,{0,15}},
                               none,none,none},
                       2 =>
                           {t_union,
                               {t_atom,[invalid]},
                               {t_list,{t_atom,[mark]},nil},
                               none,none,none,none}}}}]}}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {gc_bif,'band',
            {f,5},
            2,
            [{tr,{x,1},
                 {t_union,{t_atom,[bad]},
                          none,
                          {t_integer,{0,15}},
                          none,none,none}},
             {integer,10}],
            {x,2}}.
    {test,is_eq_exact,{f,5},[{tr,{x,2},{t_integer,{0,10}}},{integer,0}]}.
    {line,[{location,"artifacts/beam-local/part-2363/flag_pair.erl",6}]}.
    {gc_bif,'bor',{f,0},2,[{tr,{x,1},{t_integer,{0,15}}},{integer,2}],{x,1}}.
    {test_heap,3,2}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {put_tuple2,{x,0},{list,[{x,1},{x,0}]}}.
    {deallocate,0}.
    return.
  {label,5}.
    {deallocate,0}.
    return.


{function, fold, 2, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2363/flag_pair.erl",9}]}.
    {func_info,{atom,flag_pair},{atom,fold},2}.
  {label,7}.
    {'%',{var_info,{x,1},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_integer,{0,15}},
                                     2 => {t_list,{t_atom,[mark]},nil}}}}]}}.
    {test,is_nonempty_list,{f,12},[{x,0}]}.
    {get_list,{x,0},{x,2},{x,0}}.
    {select_val,{x,2},
                {f,13},
                {list,[{atom,a},
                       {f,11},
                       {atom,b},
                       {f,10},
                       {atom,flag},
                       {f,9},
                       {atom,keep},
                       {f,8}]}}.
  {label,8}.
    {call_only,2,{f,7}}. % fold/2
  {label,9}.
    {test_heap,5,2}.
    {get_tuple_element,{x,1},0,{x,2}}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {put_list,{atom,mark},{x,1},{x,1}}.
    {put_tuple2,{x,1},{list,[{x,2},{x,1}]}}.
    {call_only,2,{f,7}}. % fold/2
  {label,10}.
    {get_tuple_element,{x,1},0,{x,2}}.
    {line,[{location,"artifacts/beam-local/part-2363/flag_pair.erl",10}]}.
    {gc_bif,'bor',{f,0},3,[{tr,{x,2},{t_integer,{0,15}}},{integer,8}],{x,2}}.
    {test_heap,3,3}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {put_tuple2,{x,1},{list,[{x,2},{x,1}]}}.
    {call_only,2,{f,7}}. % fold/2
  {label,11}.
    {get_tuple_element,{x,1},0,{x,2}}.
    {line,[{location,"artifacts/beam-local/part-2363/flag_pair.erl",11}]}.
    {gc_bif,'bor',{f,0},3,[{tr,{x,2},{t_integer,{0,15}}},{integer,2}],{x,2}}.
    {test_heap,3,3}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {put_tuple2,{x,1},{list,[{x,2},{x,1}]}}.
    {call_only,2,{f,7}}. % fold/2
  {label,12}.
    {test,is_nil,{f,13},[{x,0}]}.
    {move,{x,1},{x,0}}.
    return.
  {label,13}.
    {move,{literal,{bad,invalid}},{x,0}}.
    return.


{function, unsafe, 2, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2363/flag_pair.erl",15}]}.
    {func_info,{atom,flag_pair},{atom,unsafe},2}.
  {label,15}.
    {test,is_nonempty_list,{f,19},[{x,0}]}.
    {get_list,{x,0},{x,2},{x,0}}.
    {select_val,{x,2},
                {f,20},
                {list,[{atom,a},
                       {f,18},
                       {atom,flag},
                       {f,17},
                       {atom,keep},
                       {f,16}]}}.
  {label,16}.
    {test,is_tuple,{f,20},[{x,1}]}.
    {test,test_arity,{f,20},[{x,1},2]}.
    {call_only,2,{f,15}}. % unsafe/2
  {label,17}.
    {test,is_tuple,{f,20},[{x,1}]}.
    {test,test_arity,{f,20},[{x,1},2]}.
    {test_heap,5,2}.
    {get_tuple_element,{x,1},0,{x,2}}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {put_list,{atom,mark},{x,1},{x,1}}.
    {put_tuple2,{x,1},{list,[{x,2},{x,1}]}}.
    {call_only,2,{f,15}}. % unsafe/2
  {label,18}.
    {test,is_tuple,{f,20},[{x,1}]}.
    {test,test_arity,{f,20},[{x,1},2]}.
    {get_tuple_element,{x,1},0,{x,2}}.
    {line,[{location,"artifacts/beam-local/part-2363/flag_pair.erl",16}]}.
    {gc_bif,'bor',{f,0},3,[{x,2},{integer,2}],{x,2}}.
    {test_heap,3,3}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {put_tuple2,{x,1},{list,[{x,2},{x,1}]}}.
    {call_only,2,{f,15}}. % unsafe/2
  {label,19}.
    {test,is_nil,{f,20},[{x,0}]}.
    {test,is_tuple,{f,20},[{x,1}]}.
    {test,test_arity,{f,20},[{x,1},2]}.
    {move,{x,1},{x,0}}.
    return.
  {label,20}.
    {move,{literal,{bad,invalid}},{x,0}}.
    return.


{function, module_info, 0, 22}.
  {label,21}.
    {line,[]}.
    {func_info,{atom,flag_pair},{atom,module_info},0}.
  {label,22}.
    {move,{atom,flag_pair},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 24}.
  {label,23}.
    {line,[]}.
    {func_info,{atom,flag_pair},{atom,module_info},1}.
  {label,24}.
    {move,{x,0},{x,1}}.
    {move,{atom,flag_pair},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
