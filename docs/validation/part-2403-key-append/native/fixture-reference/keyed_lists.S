{module, keyed_lists}.  %% version = 0

{exports, [{add,4},{insert,2},{module_info,0},{module_info,1}]}.

{attributes, []}.

{labels, 15}.


{function, insert, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2402/next-probe/keyed_lists.erl",
                     3}]}.
    {func_info,{atom,keyed_lists},{atom,insert},2}.
  {label,2}.
    {test,is_tuple,{f,1},[{x,0}]}.
    {test,test_arity,{f,1},[{x,0},2]}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {get_tuple_element,{x,0},0,{x,0}}.
    {move,{x,1},{x,2}}.
    {move,{integer,1},{x,1}}.
    {call_ext,3,{extfunc,lists,keyfind,3}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {call_last,3,{f,4},2}. % integrate/3


{function, integrate, 3, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2402/next-probe/keyed_lists.erl",
                     4}]}.
    {func_info,{atom,keyed_lists},{atom,integrate},3}.
  {label,4}.
    {'%',{var_info,{x,0},
                   [{type,{t_union,{t_atom,[false]},
                                   none,none,
                                   {t_tuple,1,false,#{}},
                                   none,none}}]}}.
    {'%',{var_info,{x,1},[{type,{t_tuple,2,true,#{}}}]}}.
    {test,is_tuple,
          {f,5},
          [{tr,{x,0},
               {t_union,{t_atom,[false]},
                        none,none,
                        {t_tuple,1,false,#{}},
                        none,none}}]}.
    {test,test_arity,{f,3},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,3}}.
    {get_tuple_element,{x,1},0,{x,4}}.
    {test,is_eq_exact,{f,3},[{x,4},{x,3}]}.
    {allocate,2,4}.
    {move,{x,3},{y,0}}.
    {move,{x,2},{y,1}}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {test_heap,3,1}.
    {put_tuple2,{x,3},{list,[{y,0},{x,0}]}}.
    {move,{integer,1},{x,1}}.
    {move,{y,1},{x,2}}.
    {move,{y,0},{x,0}}.
    {call_ext_last,4,{extfunc,lists,keyreplace,4},2}.
  {label,5}.
    {test_heap,2,3}.
    {put_list,{x,1},{x,2},{x,0}}.
    return.


{function, add, 4, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2402/next-probe/keyed_lists.erl",
                     6}]}.
    {func_info,{atom,keyed_lists},{atom,add},4}.
  {label,7}.
    {test,is_tagged_tuple,{f,8},[{x,2},2,{atom,present}]}.
    {get_tuple_element,{x,2},1,{x,2}}.
    {test,is_tuple,{f,8},[{x,2}]}.
    {test,test_arity,{f,8},[{x,2},2]}.
    {get_tuple_element,{x,2},0,{x,2}}.
    {test,is_eq_exact,{f,8},[{x,2},{x,0}]}.
    {move,{x,3},{x,0}}.
    return.
  {label,8}.
    {allocate,3,4}.
    {move,{x,3},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{y,2}}.
    {move,{x,3},{x,2}}.
    {move,{integer,1},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2402/next-probe/keyed_lists.erl",
                     8}]}.
    {call_ext,3,{extfunc,lists,keyfind,3}}.
    {test,is_tuple,
          {f,9},
          [{tr,{x,0},
               {t_union,{t_atom,[false]},
                        none,none,
                        {t_tuple,1,false,#{}},
                        none,none}}]}.
    {test,test_arity,{f,10},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,10},[{x,1},{y,2}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {move,{y,1},{x,0}}.
    {init_yregs,{list,[{y,1}]}}.
    {line,[{location,"artifacts/beam-local/part-2402/next-probe/keyed_lists.erl",
                     9}]}.
    {call_ext,2,{extfunc,erlang,'++',2}}.
    {test_heap,3,1}.
    {put_tuple2,{x,3},{list,[{y,2},{x,0}]}}.
    {move,{integer,1},{x,1}}.
    {move,{y,0},{x,2}}.
    {move,{y,2},{x,0}}.
    {call_ext_last,4,{extfunc,lists,keyreplace,4},3}.
  {label,9}.
    {test_heap,5,0}.
    {put_tuple2,{x,0},{list,[{y,2},{y,1}]}}.
    {put_list,{x,0},{y,0},{x,0}}.
    {deallocate,3}.
    return.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2402/next-probe/keyed_lists.erl",
                     8}]}.
    {case_end,{x,0}}.


{function, module_info, 0, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,keyed_lists},{atom,module_info},0}.
  {label,12}.
    {move,{atom,keyed_lists},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 14}.
  {label,13}.
    {line,[]}.
    {func_info,{atom,keyed_lists},{atom,module_info},1}.
  {label,14}.
    {move,{x,0},{x,1}}.
    {move,{atom,keyed_lists},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
