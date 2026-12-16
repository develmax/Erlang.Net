{module, projected_calls}.  %% version = 0

{exports, [{keep,1},{module_info,0},{module_info,1},{other,1},{run,1}]}.

{attributes, []}.

{labels, 25}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2487/next-probe/projected_calls.erl",
                     3}]}.
    {func_info,{atom,projected_calls},{atom,run},1}.
  {label,2}.
    {gc_bif,length,{f,0},1,[{x,0}],{x,1}}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {move,{atom,size},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,0},{x,0}}.
    {call_last,1,{f,22},1}. % '-run/1-lc$^0/1-0-'/1


{function, other, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2487/next-probe/projected_calls.erl",
                     4}]}.
    {func_info,{atom,projected_calls},{atom,other},1}.
  {label,4}.
    {gc_bif,length,{f,0},1,[{x,0}],{x,1}}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {move,{atom,size},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,0},{x,0}}.
    {call_last,1,{f,18},1}. % '-other/1-lc$^0/1-0-'/1


{function, keep, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2487/next-probe/projected_calls.erl",
                     5}]}.
    {func_info,{atom,projected_calls},{atom,keep},1}.
  {label,6}.
    {gc_bif,length,{f,0},1,[{x,0}],{x,1}}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {move,{atom,size},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,0},{x,0}}.
    {call_last,1,{f,14},1}. % '-keep/1-lc$^0/1-0-'/1


{function, step, 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2487/next-probe/projected_calls.erl",
                     6}]}.
    {func_info,{atom,projected_calls},{atom,step},1}.
  {label,8}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,step},{x,0}]}}.
    return.


{function, module_info, 0, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,projected_calls},{atom,module_info},0}.
  {label,10}.
    {move,{atom,projected_calls},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,projected_calls},{atom,module_info},1}.
  {label,12}.
    {move,{x,0},{x,1}}.
    {move,{atom,projected_calls},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-keep/1-lc$^0/1-0-', 1, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2487/next-probe/projected_calls.erl",
                     5}]}.
    {func_info,{atom,projected_calls},{atom,'-keep/1-lc$^0/1-0-'},1}.
  {label,14}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,16},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tuple,{f,15},[{x,1}]}.
    {test,test_arity,{f,15},[{x,1},2]}.
    {allocate,2,2}.
    {move,{x,0},{y,1}}.
    {get_tuple_element,{x,1},0,{x,0}}.
    {get_tuple_element,{x,1},1,{y,0}}.
    {call,1,{f,8}}. % step/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[step]}}}}]}}.
    {swap,{y,1},{x,0}}.
    {call,1,{f,14}}. % '-keep/1-lc$^0/1-0-'/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_list,
                     {t_tuple,2,true,
                         #{1 => {t_tuple,2,true,#{1 => {t_atom,[step]}}}}},
                     nil}}]}}.
    {test_heap,5,1}.
    {put_tuple2,{x,1},{list,[{y,1},{y,0}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,2}.
    return.
  {label,15}.
    {call_only,1,{f,14}}. % '-keep/1-lc$^0/1-0-'/1
  {label,16}.
    return.


{function, '-other/1-lc$^0/1-0-', 1, 18}.
  {label,17}.
    {line,[{location,"artifacts/beam-local/part-2487/next-probe/projected_calls.erl",
                     4}]}.
    {func_info,{atom,projected_calls},{atom,'-other/1-lc$^0/1-0-'},1}.
  {label,18}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,20},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tuple,{f,19},[{x,1}]}.
    {test,test_arity,{f,19},[{x,1},3]}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {get_tuple_element,{x,1},1,{x,0}}.
    {call_ext,1,{extfunc,erlang,atom_to_list,1}}.
    {swap,{y,0},{x,0}}.
    {call,1,{f,18}}. % '-other/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_list,{t_integer,{0,1114111}},nil},
                                  nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,19}.
    {call_only,1,{f,18}}. % '-other/1-lc$^0/1-0-'/1
  {label,20}.
    return.


{function, '-run/1-lc$^0/1-0-', 1, 22}.
  {label,21}.
    {line,[{location,"artifacts/beam-local/part-2487/next-probe/projected_calls.erl",
                     3}]}.
    {func_info,{atom,projected_calls},{atom,'-run/1-lc$^0/1-0-'},1}.
  {label,22}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,24},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {test,is_tuple,{f,23},[{x,1}]}.
    {test,test_arity,{f,23},[{x,1},2]}.
    {allocate,1,2}.
    {move,{x,0},{y,0}}.
    {get_tuple_element,{x,1},0,{x,0}}.
    {call,1,{f,8}}. % step/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[step]}}}}]}}.
    {swap,{y,0},{x,0}}.
    {call,1,{f,22}}. % '-run/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[step]}}},
                                  nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,23}.
    {call_only,1,{f,22}}. % '-run/1-lc$^0/1-0-'/1
  {label,24}.
    return.
