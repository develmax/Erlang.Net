{module, tagged_prefix}.  %% version = 0

{exports, [{duo,1},{module_info,0},{module_info,1},{open,1},{run,1}]}.

{attributes, []}.

{labels, 29}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2528/next-probe/tagged_prefix.erl",
                     3}]}.
    {func_info,{atom,tagged_prefix},{atom,run},1}.
  {label,2}.
    {test,is_tuple,{f,7},[{x,0}]}.
    {test,test_arity,{f,7},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {select_val,{x,1},
                {f,6},
                {list,[{atom,alpha},
                       {f,5},
                       {atom,beta},
                       {f,4},
                       {atom,gamma},
                       {f,3}]}}.
  {label,3}.
    {allocate,0,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2528/next-probe/tagged_prefix.erl",
                     6}]}.
    {call,1,{f,20}}. % a/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[a]}}}}]}}.
    {test_heap,2,1}.
    {put_list,{literal,<<0:2>>},{x,0},{x,0}}.
    {deallocate,0}.
    return.
  {label,4}.
    {allocate,0,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2528/next-probe/tagged_prefix.erl",
                     10}]}.
    {call,1,{f,24}}. % c/1
    {test_heap,2,1}.
    {put_list,{literal,<<2:2>>},{x,0},{x,0}}.
    {deallocate,0}.
    return.
  {label,5}.
    {allocate,0,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2528/next-probe/tagged_prefix.erl",
                     8}]}.
    {call,1,{f,22}}. % b/1
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {test_heap,2,1}.
    {put_list,{literal,<<1:2>>},{x,0},{x,0}}.
    {deallocate,0}.
    return.
  {label,6}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2528/next-probe/tagged_prefix.erl",
                     5}]}.
    if_end.
  {label,7}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2528/next-probe/tagged_prefix.erl",
                     4}]}.
    {badmatch,{x,0}}.


{function, duo, 1, 9}.
  {label,8}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2528/next-probe/tagged_prefix.erl",
                     12}]}.
    {func_info,{atom,tagged_prefix},{atom,duo},1}.
  {label,9}.
    {test,is_tuple,{f,13},[{x,0}]}.
    {test,test_arity,{f,13},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {select_val,{x,1},{f,12},{list,[{atom,a},{f,11},{atom,z},{f,10}]}}.
  {label,10}.
    {allocate,0,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2528/next-probe/tagged_prefix.erl",
                     14}]}.
    {call,1,{f,20}}. % a/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[a]}}}}]}}.
    {test_heap,2,1}.
    {put_list,{atom,left},{x,0},{x,0}}.
    {deallocate,0}.
    return.
  {label,11}.
    {allocate,0,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2528/next-probe/tagged_prefix.erl",
                     15}]}.
    {call,1,{f,22}}. % b/1
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {test_heap,2,1}.
    {put_list,{atom,right},{x,0},{x,0}}.
    {deallocate,0}.
    return.
  {label,12}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2528/next-probe/tagged_prefix.erl",
                     14}]}.
    if_end.
  {label,13}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2528/next-probe/tagged_prefix.erl",
                     13}]}.
    {badmatch,{x,0}}.


{function, open, 1, 15}.
  {label,14}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2528/next-probe/tagged_prefix.erl",
                     17}]}.
    {func_info,{atom,tagged_prefix},{atom,open},1}.
  {label,15}.
    {test,is_tuple,{f,18},[{x,0}]}.
    {test,test_arity,{f,18},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {test,is_eq_exact,{f,16},[{x,1},{atom,ok}]}.
    {allocate,0,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2528/next-probe/tagged_prefix.erl",
                     19}]}.
    {call,1,{f,20}}. % a/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[a]}}}}]}}.
    {test_heap,2,1}.
    {put_list,{atom,ready},{x,0},{x,0}}.
    {deallocate,0}.
    return.
  {label,16}.
    {test,is_atom,{f,17},[{x,1}]}.
    {allocate,0,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2528/next-probe/tagged_prefix.erl",
                     20}]}.
    {call,1,{f,22}}. % b/1
    {'%',{var_info,{x,0},[{type,{t_cons,any,nil}}]}}.
    {test_heap,2,1}.
    {put_list,{atom,atom},{x,0},{x,0}}.
    {deallocate,0}.
    return.
  {label,17}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2528/next-probe/tagged_prefix.erl",
                     19}]}.
    if_end.
  {label,18}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2528/next-probe/tagged_prefix.erl",
                     18}]}.
    {badmatch,{x,0}}.


{function, a, 1, 20}.
  {label,19}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2528/next-probe/tagged_prefix.erl",
                     22}]}.
    {func_info,{atom,tagged_prefix},{atom,a},1}.
  {label,20}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,a},{x,0}]}}.
    return.


{function, b, 1, 22}.
  {label,21}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2528/next-probe/tagged_prefix.erl",
                     23}]}.
    {func_info,{atom,tagged_prefix},{atom,b},1}.
  {label,22}.
    {test_heap,2,1}.
    {put_list,{x,0},nil,{x,0}}.
    return.


{function, c, 1, 24}.
  {label,23}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2528/next-probe/tagged_prefix.erl",
                     24}]}.
    {func_info,{atom,tagged_prefix},{atom,c},1}.
  {label,24}.
    {allocate,1,1}.
    {move,{x,0},{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{atom,last},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.


{function, module_info, 0, 26}.
  {label,25}.
    {line,[]}.
    {func_info,{atom,tagged_prefix},{atom,module_info},0}.
  {label,26}.
    {move,{atom,tagged_prefix},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 28}.
  {label,27}.
    {line,[]}.
    {func_info,{atom,tagged_prefix},{atom,module_info},1}.
  {label,28}.
    {move,{x,0},{x,1}}.
    {move,{atom,tagged_prefix},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
