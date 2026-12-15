{module, bound_literals}.  %% version = 0

{exports, [{arg,2},
           {capture,1},
           {check,2},
           {guarded,2},
           {module_info,0},
           {module_info,1},
           {repeat,2},
           {route,1}]}.

{attributes, []}.

{labels, 35}.


{function, route, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2369/bound_literals.erl",3}]}.
    {func_info,{atom,bound_literals},{atom,route},1}.
  {label,2}.
    {allocate,2,1}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,0},{y,1}}.
    {move,{x,0},{x,1}}.
    {move,{atom,before},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2369/bound_literals.erl",4}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,2,1}.
    {put_list,{y,1},{literal,["tail"]},{x,1}}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2369/bound_literals.erl",6}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {bif,get,{f,0},[{atom,before}],{x,1}}.
    {move,{x,0},{y,0}}.
    {test,is_eq_exact,{f,5},[{x,1},{atom,ok}]}.
    {test,is_eq_exact,{f,3},[{y,1},{atom,ok}]}.
    {move,{literal,"tail!"},{y,1}}.
    {jump,{f,4}}.
  {label,3}.
    {move,{literal,"tail"},{y,1}}.
  {label,4}.
    {move,{y,1},{x,1}}.
    {move,{atom,after_call},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2369/bound_literals.erl",10}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{y,0},{y,1}]}}.
    {deallocate,2}.
    return.
  {label,5}.
    {test_heap,4,2}.
    {put_tuple2,{x,0},{list,[{atom,error},{x,1},{literal,"tail"}]}}.
    {deallocate,2}.
    return.


{function, guarded, 2, 7}.
  {label,6}.
    {line,[{location,"artifacts/beam-local/part-2369/bound_literals.erl",14}]}.
    {func_info,{atom,bound_literals},{atom,guarded},2}.
  {label,7}.
    {test,is_integer,{f,8},[{x,0}]}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,0},{x,1}}.
    {move,{atom,number},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2369/bound_literals.erl",16}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {line,[{location,"artifacts/beam-local/part-2369/bound_literals.erl",17}]}.
    {gc_bif,'-',{f,0},1,[{integer,13},{tr,{y,1},{t_integer,any}}],{x,1}}.
    {test_heap,4,2}.
    {put_tuple2,{x,0},{list,[{x,1},{y,0},{x,0}]}}.
    {deallocate,2}.
    return.
  {label,8}.
    {move,{atom,bad},{x,0}}.
    return.


{function, repeat, 2, 10}.
  {label,9}.
    {line,[{location,"artifacts/beam-local/part-2369/bound_literals.erl",19}]}.
    {func_info,{atom,bound_literals},{atom,repeat},2}.
  {label,10}.
    {test,is_eq_exact,{f,11},[{x,0},{atom,test}]}.
    {test,is_eq_exact,{f,12},[{x,1},{integer,13}]}.
    {move,{atom,yes},{x,0}}.
    return.
  {label,11}.
    {move,{atom,no},{x,0}}.
    return.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2369/bound_literals.erl",22}]}.
    {badmatch,{x,1}}.


{function, check, 2, 14}.
  {label,13}.
    {line,[{location,"artifacts/beam-local/part-2369/bound_literals.erl",25}]}.
    {func_info,{atom,bound_literals},{atom,check},2}.
  {label,14}.
    {test,is_eq_exact,{f,15},[{x,0},{integer,13}]}.
    {test,is_eq_exact,{f,15},[{x,1},{integer,13}]}.
    {move,{atom,same},{x,0}}.
    return.
  {label,15}.
    {move,{atom,other},{x,0}}.
    return.


{function, capture, 1, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2369/bound_literals.erl",31}]}.
    {func_info,{atom,bound_literals},{atom,capture},1}.
  {label,17}.
    {select_val,{x,0},{f,20},{list,[{atom,false},{f,19},{atom,true},{f,18}]}}.
  {label,18}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},0}.
    {make_fun3,{f,32},0,0,{x,0},{list,[]}}.
    return.
  {label,19}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},0}.
    {make_fun3,{f,34},0,0,{x,0},{list,[]}}.
    {'%',{var_info,{x,0},[{fun_type,{t_integer,{13,13}}}]}}.
    return.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2369/bound_literals.erl",33}]}.
    {case_end,{x,0}}.


{function, arg, 2, 22}.
  {label,21}.
    {line,[{location,"artifacts/beam-local/part-2369/bound_literals.erl",34}]}.
    {func_info,{atom,bound_literals},{atom,arg},2}.
  {label,22}.
    {test,is_eq_exact,{f,26},[{x,0},{integer,13}]}.
    {select_val,{x,1},{f,25},{list,[{atom,false},{f,24},{atom,true},{f,23}]}}.
  {label,23}.
    return.
  {label,24}.
    {move,{atom,false},{x,0}}.
    return.
  {label,25}.
    {line,[{location,"artifacts/beam-local/part-2369/bound_literals.erl",36}]}.
    {case_end,{x,1}}.
  {label,26}.
    {line,[{location,"artifacts/beam-local/part-2369/bound_literals.erl",35}]}.
    {badmatch,{integer,13}}.


{function, module_info, 0, 28}.
  {label,27}.
    {line,[]}.
    {func_info,{atom,bound_literals},{atom,module_info},0}.
  {label,28}.
    {move,{atom,bound_literals},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 30}.
  {label,29}.
    {line,[]}.
    {func_info,{atom,bound_literals},{atom,module_info},1}.
  {label,30}.
    {move,{x,0},{x,1}}.
    {move,{atom,bound_literals},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-capture/1-fun-0-', 1, 32}.
  {label,31}.
    {line,[{location,"artifacts/beam-local/part-2369/bound_literals.erl",33}]}.
    {func_info,{atom,bound_literals},{atom,'-capture/1-fun-0-'},1}.
  {label,32}.
    return.


{function, '-capture/1-fun-1-', 1, 34}.
  {label,33}.
    {line,[{location,"artifacts/beam-local/part-2369/bound_literals.erl",33}]}.
    {func_info,{atom,bound_literals},{atom,'-capture/1-fun-1-'},1}.
  {label,34}.
    {move,{integer,13},{x,0}}.
    return.
