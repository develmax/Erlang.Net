{module, mapped_call}.  %% version = 0

{exports, [{closed,2},{module_info,0},{module_info,1},{reverse,2},{run,2}]}.

{attributes, []}.

{labels, 25}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2519/next-probe/mapped_call.erl",
                     3}]}.
    {func_info,{atom,mapped_call},{atom,run},2}.
  {label,2}.
    {call_only,2,{f,22}}. % '-run/2-lc$^0/1-0-'/2


{function, closed, 2, 4}.
  {label,3}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2519/next-probe/mapped_call.erl",
                     4}]}.
    {func_info,{atom,mapped_call},{atom,closed},2}.
  {label,4}.
    {test_heap,{alloc,[{words,1},{floats,0},{funs,1}]},2}.
    {make_fun3,{f,20},0,0,{x,1},{list,[{x,1}]}}.
    {'%',{var_info,{x,1},[{fun_type,{t_tuple,2,true,#{}}}]}}.
    {call_only,2,{f,16}}. % '-closed/2-lc$^1/1-0-'/2


{function, reverse, 2, 6}.
  {label,5}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2519/next-probe/mapped_call.erl",
                     7}]}.
    {func_info,{atom,mapped_call},{atom,reverse},2}.
  {label,6}.
    {call_only,2,{f,12}}. % '-reverse/2-lc$^0/1-0-'/2


{function, module_info, 0, 8}.
  {label,7}.
    {line,[]}.
    {func_info,{atom,mapped_call},{atom,module_info},0}.
  {label,8}.
    {move,{atom,mapped_call},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,mapped_call},{atom,module_info},1}.
  {label,10}.
    {move,{x,0},{x,1}}.
    {move,{atom,mapped_call},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-reverse/2-lc$^0/1-0-', 2, 12}.
  {label,11}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2519/next-probe/mapped_call.erl",
                     7}]}.
    {func_info,{atom,mapped_call},{atom,'-reverse/2-lc$^0/1-0-'},2}.
  {label,12}.
    {test,is_nonempty_list,{f,13},[{x,0}]}.
    {allocate,2,2}.
    {move,{x,1},{y,1}}.
    {get_list,{x,0},{x,0},{y,0}}.
    {swap,{x,0},{x,1}}.
    {call_fun,1}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{y,1}}.
    {trim,1,1}.
    {move,{x,2},{x,0}}.
    {call,2,{f,12}}. % '-reverse/2-lc$^0/1-0-'/2
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,13}.
    {test,is_nil,{f,14},[{x,0}]}.
    return.
  {label,14}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-closed/2-lc$^1/1-0-', 2, 16}.
  {label,15}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2519/next-probe/mapped_call.erl",
                     6}]}.
    {func_info,{atom,mapped_call},{atom,'-closed/2-lc$^1/1-0-'},2}.
  {label,16}.
    {'%',{var_info,{x,1},
                   [{type,{t_fun,1,
                                 {'-closed/2-fun-0-',2},
                                 {t_tuple,2,true,#{}}}}]}}.
    {test,is_nonempty_list,{f,17},[{x,0}]}.
    {allocate,2,2}.
    {move,{x,1},{y,1}}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call_fun2,{f,20},
               1,
               {tr,{x,1},
                   {t_fun,1,{'-closed/2-fun-0-',2},{t_tuple,2,true,#{}}}}}.
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{y,1}}.
    {trim,1,1}.
    {move,{x,2},{x,0}}.
    {call,2,{f,16}}. % '-closed/2-lc$^1/1-0-'/2
    {'%',{var_info,{x,0},[{type,{t_list,{t_tuple,2,true,#{}},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,17}.
    {test,is_nil,{f,18},[{x,0}]}.
    return.
  {label,18}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-closed/2-fun-0-', 2, 20}.
  {label,19}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2519/next-probe/mapped_call.erl",
                     5}]}.
    {func_info,{atom,mapped_call},{atom,'-closed/2-fun-0-'},2}.
  {label,20}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,1},{x,0}]}}.
    return.


{function, '-run/2-lc$^0/1-0-', 2, 22}.
  {label,21}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2519/next-probe/mapped_call.erl",
                     3}]}.
    {func_info,{atom,mapped_call},{atom,'-run/2-lc$^0/1-0-'},2}.
  {label,22}.
    {test,is_nonempty_list,{f,23},[{x,0}]}.
    {allocate,2,2}.
    {move,{x,1},{y,1}}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call_fun,1}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{y,1}}.
    {trim,1,1}.
    {move,{x,2},{x,0}}.
    {call,2,{f,22}}. % '-run/2-lc$^0/1-0-'/2
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,23}.
    {test,is_nil,{f,24},[{x,0}]}.
    return.
  {label,24}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.
