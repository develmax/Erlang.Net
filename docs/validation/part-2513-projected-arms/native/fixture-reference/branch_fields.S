{module, branch_fields}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{run,2},{scaled,2}]}.

{attributes, []}.

{labels, 17}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2513/next-probe/branch_fields.erl",
                     3}]}.
    {func_info,{atom,branch_fields},{atom,run},2}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,0},3,{atom,packet}]}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {test,is_eq_exact,{f,3},[{x,0},{atom,none}]}.
    {allocate,0,3}.
    {move,{x,2},{x,0}}.
    {call,2,{f,8}}. % first/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {test_heap,4,1}.
    {put_list,{x,0},{literal,[done]},{x,0}}.
    {put_list,{atom,start},{x,0},{x,0}}.
    {deallocate,0}.
    return.
  {label,3}.
    {allocate,2,3}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,2},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2513/next-probe/branch_fields.erl",
                     4}]}.
    {call,2,{f,8}}. % first/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{y,1}}.
    {trim,1,1}.
    {move,{x,2},{x,0}}.
    {call,2,{f,12}}. % second/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {test_heap,8,1}.
    {put_list,{x,0},{literal,[done]},{x,0}}.
    {put_list,{atom,sep},{x,0},{x,0}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {put_list,{atom,start},{x,0},{x,0}}.
    {deallocate,1}.
    return.


{function, scaled, 2, 5}.
  {label,4}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2513/next-probe/branch_fields.erl",
                     5}]}.
    {func_info,{atom,branch_fields},{atom,scaled},2}.
  {label,5}.
    {test,is_tagged_tuple,{f,4},[{x,0},3,{atom,packet}]}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {test,is_eq_exact,{f,6},[{x,0},{atom,none}]}.
    {allocate,0,3}.
    {move,{integer,7},{x,3}}.
    {move,{x,2},{x,0}}.
    {move,{integer,1},{x,2}}.
    {call,4,{f,10}}. % first/4
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,4,true,
                                   #{3 => {t_integer,{1,1}},
                                     4 => {t_integer,{7,7}}}}}]}}.
    {test_heap,2,1}.
    {put_list,{x,0},{literal,[done]},{x,0}}.
    {deallocate,0}.
    return.
  {label,6}.
    {allocate,2,3}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{integer,7},{x,3}}.
    {move,{x,2},{x,0}}.
    {move,{integer,1},{x,2}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2513/next-probe/branch_fields.erl",
                     6}]}.
    {call,4,{f,10}}. % first/4
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,4,true,
                                   #{3 => {t_integer,{1,1}},
                                     4 => {t_integer,{7,7}}}}}]}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{y,1}}.
    {trim,1,1}.
    {move,{x,2},{x,0}}.
    {call,2,{f,12}}. % second/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {test_heap,4,1}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.


{function, first, 2, 8}.
  {label,7}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2513/next-probe/branch_fields.erl",
                     7}]}.
    {func_info,{atom,branch_fields},{atom,first},2}.
  {label,8}.
    {allocate_heap,2,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {bif,get,{f,0},[{atom,order}],{x,0}}.
    {put_list,{atom,first},{x,0},{x,1}}.
    {move,{atom,order},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{y,1},{y,0}]}}.
    {deallocate,2}.
    return.


{function, first, 4, 10}.
  {label,9}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2513/next-probe/branch_fields.erl",
                     8}]}.
    {func_info,{atom,branch_fields},{atom,first},4}.
  {label,10}.
    {'%',{var_info,{x,2},[{type,{t_integer,{1,1}}}]}}.
    {'%',{var_info,{x,3},[{type,{t_integer,{7,7}}}]}}.
    {allocate_heap,2,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {bif,get,{f,0},[{atom,order}],{x,0}}.
    {put_list,{atom,first},{x,0},{x,1}}.
    {move,{atom,order},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,5,0}.
    {put_tuple2,{x,0},{list,[{y,1},{y,0},{integer,1},{integer,7}]}}.
    {deallocate,2}.
    return.


{function, second, 2, 12}.
  {label,11}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2513/next-probe/branch_fields.erl",
                     9}]}.
    {func_info,{atom,branch_fields},{atom,second},2}.
  {label,12}.
    {allocate_heap,2,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {bif,get,{f,0},[{atom,order}],{x,0}}.
    {put_list,{atom,second},{x,0},{x,1}}.
    {move,{atom,order},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{y,1},{y,0}]}}.
    {deallocate,2}.
    return.


{function, module_info, 0, 14}.
  {label,13}.
    {line,[]}.
    {func_info,{atom,branch_fields},{atom,module_info},0}.
  {label,14}.
    {move,{atom,branch_fields},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 16}.
  {label,15}.
    {line,[]}.
    {func_info,{atom,branch_fields},{atom,module_info},1}.
  {label,16}.
    {move,{x,0},{x,1}}.
    {move,{atom,branch_fields},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
