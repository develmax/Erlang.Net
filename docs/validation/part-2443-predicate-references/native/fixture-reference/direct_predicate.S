{module, direct_predicate}.  %% version = 0

{exports, [{accept,1},
           {deep,1},
           {keep,1},
           {module_info,0},
           {module_info,1},
           {positive,1},
           {project,1},
           {run,1},
           {tagged,1}]}.

{attributes, []}.

{labels, 24}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2443/next-probe/direct_predicate.erl",
                     3}]}.
    {func_info,{atom,direct_predicate},{atom,run},1}.
  {label,2}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,15},0,0,{x,1},{list,[]}}.
    {'%',{var_info,{x,1},[{fun_type,{t_atom,[false,true]}}]}}.
    {move,{atom,none},{x,2}}.
    {call_only,3,{f,12}}. % pick/3


{function, project, 1, 4}.
  {label,3}.
    {line,[{location,"artifacts/beam-local/part-2443/next-probe/direct_predicate.erl",
                     4}]}.
    {func_info,{atom,direct_predicate},{atom,project},1}.
  {label,4}.
    {bif,element,{f,0},[{integer,2},{x,0}],{x,0}}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,17},0,0,{x,1},{list,[]}}.
    {'%',{var_info,{x,1},[{fun_type,{t_atom,[false,true]}}]}}.
    {move,{atom,none},{x,2}}.
    {call_only,3,{f,12}}. % pick/3


{function, deep, 1, 6}.
  {label,5}.
    {line,[{location,"artifacts/beam-local/part-2443/next-probe/direct_predicate.erl",
                     5}]}.
    {func_info,{atom,direct_predicate},{atom,deep},1}.
  {label,6}.
    {test,is_tagged_tuple,{f,5},[{x,0},3,{atom,outer}]}.
    {get_tuple_element,{x,0},2,{x,1}}.
    {test,is_tagged_tuple,{f,5},[{x,1},2,{atom,inner}]}.
    {get_tuple_element,{x,1},1,{x,0}}.
    {bif,element,{f,0},[{integer,2},{x,0}],{x,0}}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,15},0,0,{x,1},{list,[]}}.
    {'%',{var_info,{x,1},[{fun_type,{t_atom,[false,true]}}]}}.
    {move,{atom,none},{x,2}}.
    {call_only,3,{f,12}}. % pick/3


{function, tagged, 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2443/next-probe/direct_predicate.erl",
                     6}]}.
    {func_info,{atom,direct_predicate},{atom,tagged},1}.
  {label,8}.
    {test,is_tagged_tuple,{f,7},[{x,0},3,{atom,outer}]}.
    {get_tuple_element,{x,0},2,{x,1}}.
    {test,is_tagged_tuple,{f,7},[{x,1},2,{atom,inner}]}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {test,is_eq_exact,{f,7},[{x,1},{x,2}]}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},3}.
    {make_fun3,{f,15},0,0,{x,1},{list,[]}}.
    {'%',{var_info,{x,1},[{fun_type,{t_atom,[false,true]}}]}}.
    {move,{x,2},{x,0}}.
    {move,{atom,none},{x,2}}.
    {call_only,3,{f,12}}. % pick/3


{function, keep, 1, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2443/next-probe/direct_predicate.erl",
                     7}]}.
    {func_info,{atom,direct_predicate},{atom,keep},1}.
  {label,10}.
    {test_heap,{alloc,[{words,1},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,23},0,0,{x,1},{list,[{x,0}]}}.
    {'%',{var_info,{x,1},[{fun_type,{t_atom,[false,true]}}]}}.
    {move,{atom,none},{x,2}}.
    {call_only,3,{f,12}}. % pick/3


{function, pick, 3, 12}.
  {label,11}.
    {line,[{location,"artifacts/beam-local/part-2443/next-probe/direct_predicate.erl",
                     8}]}.
    {func_info,{atom,direct_predicate},{atom,pick},3}.
  {label,12}.
    {'%',{var_info,{x,1},[{type,{t_fun,1,any,{t_atom,[false,true]}}}]}}.
    {'%',{var_info,{x,2},[{type,{t_atom,[none]}}]}}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {move,{x,0},{y,1}}.
    {call_fun2,{atom,safe},1,{tr,{x,1},{t_fun,1,any,{t_atom,[false,true]}}}}.
    {'%',{var_info,{x,0},[{type,{t_atom,[false,true]}}]}}.
    {test,is_eq_exact,{f,13},[{x,0},{atom,true}]}.
    {move,{y,1},{x,0}}.
    {deallocate,2}.
    return.
  {label,13}.
    {move,{y,0},{x,0}}.
    {deallocate,2}.
    return.


{function, accept, 1, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2443/next-probe/direct_predicate.erl",
                     9}]}.
    {func_info,{atom,direct_predicate},{atom,accept},1}.
  {label,15}.
    {bif,is_atom,{f,0},[{x,0}],{x,0}}.
    return.


{function, positive, 1, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2443/next-probe/direct_predicate.erl",
                     11}]}.
    {func_info,{atom,direct_predicate},{atom,positive},1}.
  {label,17}.
    {bif,is_list,{f,0},[{x,0}],{x,0}}.
    return.


{function, module_info, 0, 19}.
  {label,18}.
    {line,[]}.
    {func_info,{atom,direct_predicate},{atom,module_info},0}.
  {label,19}.
    {move,{atom,direct_predicate},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 21}.
  {label,20}.
    {line,[]}.
    {func_info,{atom,direct_predicate},{atom,module_info},1}.
  {label,21}.
    {move,{x,0},{x,1}}.
    {move,{atom,direct_predicate},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-keep/1-fun-0-', 2, 23}.
  {label,22}.
    {line,[{location,"artifacts/beam-local/part-2443/next-probe/direct_predicate.erl",
                     7}]}.
    {func_info,{atom,direct_predicate},{atom,'-keep/1-fun-0-'},2}.
  {label,23}.
    {bif,'=:=',{f,0},[{x,1},{x,0}],{x,0}}.
    return.
