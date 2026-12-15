{module, spine_proof}.  %% version = 0

{exports, [{fold,1},
           {marked,1},
           {module_info,0},
           {module_info,1},
           {open,1},
           {unknown,1},
           {wrap,1}]}.

{attributes, []}.

{labels, 33}.


{function, wrap, 1, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2351/spine_proof.erl",3}]}.
    {func_info,{atom,spine_proof},{atom,wrap},1}.
  {label,2}.
    {test,is_nonempty_list,{f,3},[{x,0}]}.
    {get_tl,{x,0},{x,1}}.
    {test,is_nil,{f,3},[{x,1}]}.
    {call_only,1,{f,5}}. % choose/1
  {label,3}.
    {move,{atom,other},{x,0}}.
    return.


{function, choose, 1, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2351/spine_proof.erl",8}]}.
    {func_info,{atom,spine_proof},{atom,choose},1}.
  {label,5}.
    {'%',{var_info,{x,0},[{type,{t_cons,any,any}}]}}.
    {get_list,{x,0},{x,1},{x,2}}.
    {test,is_eq_exact,{f,6},[{x,1},{integer,0}]}.
    {test,is_nil,{f,4},[{x,2}]}.
    {move,nil,{x,0}}.
    return.
  {label,6}.
    {test,is_nil,{f,4},[{x,2}]}.
    return.


{function, open, 1, 8}.
  {label,7}.
    {line,[{location,"artifacts/beam-local/part-2351/spine_proof.erl",10}]}.
    {func_info,{atom,spine_proof},{atom,open},1}.
  {label,8}.
    {test,is_nonempty_list,{f,7},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,2}}.
    {test,is_eq_exact,{f,9},[{x,1},{integer,0}]}.
    {test,is_nil,{f,7},[{x,2}]}.
    {move,nil,{x,0}}.
    return.
  {label,9}.
    {test,is_nil,{f,7},[{x,2}]}.
    return.


{function, marked, 1, 11}.
  {label,10}.
    {line,[{location,"artifacts/beam-local/part-2351/spine_proof.erl",12}]}.
    {func_info,{atom,spine_proof},{atom,marked},1}.
  {label,11}.
    {allocate,0,1}.
    {call_ext,1,{extfunc,lists,droplast,1}}.
    {call_last,1,{f,31},0}. % '-marked/1-lc$^0/1-0-'/1


{function, unknown, 1, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2351/spine_proof.erl",13}]}.
    {func_info,{atom,spine_proof},{atom,unknown},1}.
  {label,13}.
    {call_only,1,{f,27}}. % '-unknown/1-lc$^0/1-0-'/1


{function, fold, 1, 15}.
  {label,14}.
    {line,[{location,"artifacts/beam-local/part-2351/spine_proof.erl",14}]}.
    {func_info,{atom,spine_proof},{atom,fold},1}.
  {label,15}.
    {allocate_heap,0,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {make_fun3,{f,25},0,0,{x,1},{list,[]}}.
    {'%',{var_info,{x,1},[{fun_type,{t_cons,any,any}}]}}.
    {move,{x,0},{x,2}}.
    {move,{x,1},{x,0}}.
    {move,nil,{x,1}}.
    {call_ext,3,{extfunc,lists,foldl,3}}.
    {call_last,1,{f,17},0}. % result/1


{function, result, 1, 17}.
  {label,16}.
    {line,[{location,"artifacts/beam-local/part-2351/spine_proof.erl",15}]}.
    {func_info,{atom,spine_proof},{atom,result},1}.
  {label,17}.
    {'%',{var_info,{x,0},[{type,{t_list,any,any}}]}}.
    {test,is_nonempty_list,{f,19},[{x,0}]}.
    {get_hd,{x,0},{x,1}}.
    {test,is_eq_exact,{f,18},[{x,1},{atom,ok}]}.
    {move,{atom,ok},{x,0}}.
    return.
  {label,18}.
    {allocate,0,1}.
    {line,[{location,"artifacts/beam-local/part-2351/spine_proof.erl",16}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    {deallocate,0}.
    return.
  {label,19}.
    {move,nil,{x,0}}.
    {jump,{f,16}}.


{function, module_info, 0, 21}.
  {label,20}.
    {line,[]}.
    {func_info,{atom,spine_proof},{atom,module_info},0}.
  {label,21}.
    {move,{atom,spine_proof},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 23}.
  {label,22}.
    {line,[]}.
    {func_info,{atom,spine_proof},{atom,module_info},1}.
  {label,23}.
    {move,{x,0},{x,1}}.
    {move,{atom,spine_proof},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-fold/1-fun-0-', 2, 25}.
  {label,24}.
    {line,[{location,"artifacts/beam-local/part-2351/spine_proof.erl",14}]}.
    {func_info,{atom,spine_proof},{atom,'-fold/1-fun-0-'},2}.
  {label,25}.
    {test_heap,2,2}.
    {put_list,{x,0},{x,1},{x,0}}.
    return.


{function, '-unknown/1-lc$^0/1-0-', 1, 27}.
  {label,26}.
    {line,[{location,"artifacts/beam-local/part-2351/spine_proof.erl",13}]}.
    {func_info,{atom,spine_proof},{atom,'-unknown/1-lc$^0/1-0-'},1}.
  {label,27}.
    {test,is_nonempty_list,{f,28},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{y,0},{x,0}}.
    {call,1,{f,27}}. % '-unknown/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{2 => {t_atom,[true]}}},
                                  nil}}]}}.
    {test_heap,5,1}.
    {put_tuple2,{x,1},{list,[{y,0},{atom,true}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,28}.
    {test,is_nil,{f,29},[{x,0}]}.
    return.
  {label,29}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-marked/1-lc$^0/1-0-', 1, 31}.
  {label,30}.
    {line,[{location,"artifacts/beam-local/part-2351/spine_proof.erl",12}]}.
    {func_info,{atom,spine_proof},{atom,'-marked/1-lc$^0/1-0-'},1}.
  {label,31}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,32},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{y,0},{x,0}}.
    {call,1,{f,31}}. % '-marked/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{2 => {t_atom,[true]}}},
                                  nil}}]}}.
    {test_heap,5,1}.
    {put_tuple2,{x,1},{list,[{y,0},{atom,true}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,32}.
    return.
