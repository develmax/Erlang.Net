{module, tuple_slice}.  %% version = 0

{exports, [{escape,0},
           {many,1},
           {module_info,0},
           {module_info,1},
           {open,1},
           {run,1}]}.

{attributes, []}.

{labels, 28}.


{function, many, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2452/expanded-probe/tuple_slice.erl",
                     3}]}.
    {func_info,{atom,tuple_slice},{atom,many},1}.
  {label,2}.
    {test,is_tuple,{f,1},[{x,0}]}.
    {test,test_arity,{f,1},[{x,0},3]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {select_val,{x,1},
                {f,1},
                {list,[{atom,k0},
                       {f,3},
                       {atom,k1},
                       {f,3},
                       {atom,k10},
                       {f,3},
                       {atom,k11},
                       {f,3},
                       {atom,k12},
                       {f,3},
                       {atom,k13},
                       {f,3},
                       {atom,k2},
                       {f,3},
                       {atom,k3},
                       {f,3},
                       {atom,k4},
                       {f,3},
                       {atom,k5},
                       {f,3},
                       {atom,k6},
                       {f,3},
                       {atom,k7},
                       {f,3},
                       {atom,k8},
                       {f,3},
                       {atom,k9},
                       {f,3}]}}.
  {label,3}.
    {call_only,1,{f,5}}. % broad/1


{function, broad, 1, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2452/expanded-probe/tuple_slice.erl",
                     17}]}.
    {func_info,{atom,tuple_slice},{atom,broad},1}.
  {label,5}.
    {'%',{var_info,{x,0},[{type,{t_tuple,3,true,#{1 => {t_atom,any}}}}]}}.
    {allocate,0,1}.
    {line,[{location,"artifacts/beam-local/part-2452/expanded-probe/tuple_slice.erl",
                     18}]}.
    {call_ext,1,{extfunc,erlang,tuple_to_list,1}}.
    {get_list,{x,0},{x,1},{x,2}}.
    {test,is_nonempty_list,{f,6},[{x,2}]}.
    {test_heap,2,3}.
    {get_tl,{x,2},{x,0}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2452/expanded-probe/tuple_slice.erl",
                     19}]}.
    {call_ext_last,1,{extfunc,erlang,list_to_tuple,1},0}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2452/expanded-probe/tuple_slice.erl",
                     18}]}.
    {badmatch,{x,0}}.


{function, run, 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2452/expanded-probe/tuple_slice.erl",
                     20}]}.
    {func_info,{atom,tuple_slice},{atom,run},1}.
  {label,8}.
    {test,is_tuple,{f,7},[{x,0}]}.
    {select_tuple_arity,{tr,{x,0},{t_tuple,0,false,#{}}},
                        {f,7},
                        {list,[2,{f,11},3,{f,10},4,{f,9}]}}.
  {label,9}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,7},[{x,1},{atom,c}]}.
    {jump,{f,12}}.
  {label,10}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,7},[{x,1},{atom,b}]}.
    {jump,{f,12}}.
  {label,11}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {test,is_eq_exact,{f,7},[{x,1},{atom,a}]}.
  {label,12}.
    {call_only,1,{f,14}}. % slice/1


{function, slice, 1, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2452/expanded-probe/tuple_slice.erl",
                     23}]}.
    {func_info,{atom,tuple_slice},{atom,slice},1}.
  {label,14}.
    {'%',{var_info,{x,0},
                   [{type,{t_union,none,none,none,
                                   [{{2,{t_atom,[a]}},
                                     {t_tuple,2,true,#{1 => {t_atom,[a]}}}},
                                    {{3,{t_atom,[b]}},
                                     {t_tuple,3,true,#{1 => {t_atom,[b]}}}},
                                    {{4,{t_atom,[c]}},
                                     {t_tuple,4,true,#{1 => {t_atom,[c]}}}}],
                                   none,none}}]}}.
    {allocate,0,1}.
    {line,[{location,"artifacts/beam-local/part-2452/expanded-probe/tuple_slice.erl",
                     24}]}.
    {call_ext,1,{extfunc,erlang,tuple_to_list,1}}.
    {test,is_nonempty_list,{f,15},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,2}}.
    {test,is_nonempty_list,{f,15},[{x,2}]}.
    {test_heap,2,3}.
    {get_tl,{x,2},{x,0}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2452/expanded-probe/tuple_slice.erl",
                     25}]}.
    {call_ext_last,1,{extfunc,erlang,list_to_tuple,1},0}.
  {label,15}.
    {line,[{location,"artifacts/beam-local/part-2452/expanded-probe/tuple_slice.erl",
                     24}]}.
    {badmatch,{x,0}}.


{function, open, 1, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2452/expanded-probe/tuple_slice.erl",
                     26}]}.
    {func_info,{atom,tuple_slice},{atom,open},1}.
  {label,17}.
    {allocate,0,1}.
    {line,[{location,"artifacts/beam-local/part-2452/expanded-probe/tuple_slice.erl",
                     27}]}.
    {call_ext,1,{extfunc,erlang,tuple_to_list,1}}.
    {test,is_nonempty_list,{f,18},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,2}}.
    {test,is_nonempty_list,{f,18},[{x,2}]}.
    {test_heap,2,3}.
    {get_tl,{x,2},{x,0}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2452/expanded-probe/tuple_slice.erl",
                     28}]}.
    {call_ext_last,1,{extfunc,erlang,list_to_tuple,1},0}.
  {label,18}.
    {line,[{location,"artifacts/beam-local/part-2452/expanded-probe/tuple_slice.erl",
                     27}]}.
    {badmatch,{x,0}}.


{function, escape, 0, 20}.
  {label,19}.
    {line,[{location,"artifacts/beam-local/part-2452/expanded-probe/tuple_slice.erl",
                     29}]}.
    {func_info,{atom,tuple_slice},{atom,escape},0}.
  {label,20}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},0}.
    {make_fun3,{f,22},0,0,{x,0},{list,[]}}.
    {'%',{var_info,{x,0},[{fun_type,{t_tuple,1,false,#{}}}]}}.
    return.


{function, indirect, 1, 22}.
  {label,21}.
    {line,[{location,"artifacts/beam-local/part-2452/expanded-probe/tuple_slice.erl",
                     30}]}.
    {func_info,{atom,tuple_slice},{atom,indirect},1}.
  {label,22}.
    {allocate,0,1}.
    {line,[{location,"artifacts/beam-local/part-2452/expanded-probe/tuple_slice.erl",
                     31}]}.
    {call_ext,1,{extfunc,erlang,tuple_to_list,1}}.
    {test,is_nonempty_list,{f,23},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,2}}.
    {test,is_nonempty_list,{f,23},[{x,2}]}.
    {test_heap,2,3}.
    {get_tl,{x,2},{x,0}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2452/expanded-probe/tuple_slice.erl",
                     32}]}.
    {call_ext_last,1,{extfunc,erlang,list_to_tuple,1},0}.
  {label,23}.
    {line,[{location,"artifacts/beam-local/part-2452/expanded-probe/tuple_slice.erl",
                     31}]}.
    {badmatch,{x,0}}.


{function, module_info, 0, 25}.
  {label,24}.
    {line,[]}.
    {func_info,{atom,tuple_slice},{atom,module_info},0}.
  {label,25}.
    {move,{atom,tuple_slice},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 27}.
  {label,26}.
    {line,[]}.
    {func_info,{atom,tuple_slice},{atom,module_info},1}.
  {label,27}.
    {move,{x,0},{x,1}}.
    {move,{atom,tuple_slice},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
