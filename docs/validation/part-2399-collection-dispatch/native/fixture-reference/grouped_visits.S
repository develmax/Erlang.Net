{module, grouped_visits}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{visit,1}]}.

{attributes, []}.

{labels, 16}.


{function, visit, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2398/next-probe/grouped_visits.erl",
                     3}]}.
    {func_info,{atom,grouped_visits},{atom,visit},1}.
  {label,2}.
    {test,is_nonempty_list,{f,5},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,2}}.
    {test,is_eq_exact,{f,3},[{x,2},{literal,[[]]}]}.
    {move,{x,1},{x,0}}.
    {call_only,1,{f,2}}. % visit/1
  {label,3}.
    {allocate_heap,1,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {move,{x,0},{y,0}}.
    {make_fun3,{f,14},0,0,{x,0},{list,[]}}.
    {'%',{var_info,{x,0},[{fun_type,{t_atom,[false,true]}}]}}.
    {move,{y,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2398/next-probe/grouped_visits.erl",
                     6}]}.
    {call_ext,2,{extfunc,lists,all,2}}.
    {test,is_eq_exact,{f,4},[{x,0},{atom,true}]}.
    {move,{atom,active},{x,1}}.
    {move,{atom,state},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2398/next-probe/grouped_visits.erl",
                     8}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},0}.
    {make_fun3,{f,12},0,0,{x,0},{list,[]}}.
    {move,{y,0},{x,1}}.
    {line,[{location,"artifacts/beam-local/part-2398/next-probe/grouped_visits.erl",
                     9}]}.
    {call_ext_last,2,{extfunc,lists,foreach,2},1}.
  {label,4}.
    {move,{y,0},{x,0}}.
    {call_ext_last,1,{extfunc,erlang,term_to_binary,1},1}.
  {label,5}.
    {test,is_map,{f,6},[{x,0}]}.
    {get_map_elements,{f,6},
                      {tr,{x,0},{t_map,any,any}},
                      {list,[{atom,inside},{x,1}]}}.
    {move,{x,1},{x,0}}.
    {call_only,1,{f,2}}. % visit/1
  {label,6}.
    {call_ext_only,1,{extfunc,erlang,term_to_binary,1}}.


{function, module_info, 0, 8}.
  {label,7}.
    {line,[]}.
    {func_info,{atom,grouped_visits},{atom,module_info},0}.
  {label,8}.
    {move,{atom,grouped_visits},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,grouped_visits},{atom,module_info},1}.
  {label,10}.
    {move,{x,0},{x,1}}.
    {move,{atom,grouped_visits},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-visit/1-fun-1-', 1, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2398/next-probe/grouped_visits.erl",
                     9}]}.
    {func_info,{atom,grouped_visits},{atom,'-visit/1-fun-1-'},1}.
  {label,12}.
    {test,is_tuple,{f,11},[{x,0}]}.
    {test,test_arity,{f,11},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {swap,{x,0},{x,1}}.
    {call_ext_only,2,{extfunc,erlang,put,2}}.


{function, '-visit/1-fun-0-', 1, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2398/next-probe/grouped_visits.erl",
                     6}]}.
    {func_info,{atom,grouped_visits},{atom,'-visit/1-fun-0-'},1}.
  {label,14}.
    {test,is_tuple,{f,15},[{x,0}]}.
    {test,test_arity,{f,15},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,0}}.
    {bif,is_atom,{f,0},[{x,0}],{x,0}}.
    return.
  {label,15}.
    {move,{atom,false},{x,0}}.
    return.
