{module, loop_sources}.  %% version = 0

{exports, [{either,2},{module_info,0},{module_info,1},{open,1},{run,1}]}.

{attributes, []}.

{labels, 32}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2524/next-probe/loop_sources.erl",
                     3}]}.
    {func_info,{atom,loop_sources},{atom,run},1}.
  {label,2}.
    {allocate,0,1}.
    {call,1,{f,4}}. % produce/1
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {call_last,1,{f,6},0}. % project/1


{function, produce, 1, 4}.
  {label,3}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2524/next-probe/loop_sources.erl",
                     4}]}.
    {func_info,{atom,loop_sources},{atom,produce},1}.
  {label,4}.
    {call_ext_only,1,{extfunc,lists,reverse,1}}.


{function, project, 1, 6}.
  {label,5}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2524/next-probe/loop_sources.erl",
                     5}]}.
    {func_info,{atom,loop_sources},{atom,project},1}.
  {label,6}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {call_only,1,{f,30}}. % '-project/1-lc$^0/1-0-'/1


{function, pair, 1, 8}.
  {label,7}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2524/next-probe/loop_sources.erl",
                     6}]}.
    {func_info,{atom,loop_sources},{atom,pair},1}.
  {label,8}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,y},{x,0}]}}.
    return.


{function, open, 1, 10}.
  {label,9}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2524/next-probe/loop_sources.erl",
                     7}]}.
    {func_info,{atom,loop_sources},{atom,open},1}.
  {label,10}.
    {call_only,1,{f,26}}. % '-open/1-lc$^0/1-0-'/1


{function, either, 2, 12}.
  {label,11}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2524/next-probe/loop_sources.erl",
                     8}]}.
    {func_info,{atom,loop_sources},{atom,either},2}.
  {label,12}.
    {select_val,{x,0},{f,11},{list,[{atom,false},{f,14},{atom,true},{f,13}]}}.
  {label,13}.
    {allocate,0,2}.
    {move,{x,1},{x,0}}.
    {call,1,{f,4}}. % produce/1
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {call_last,1,{f,16},0}. % mixed/1
  {label,14}.
    {move,{x,1},{x,0}}.
    {call_only,1,{f,16}}. % mixed/1


{function, mixed, 1, 16}.
  {label,15}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2524/next-probe/loop_sources.erl",
                     10}]}.
    {func_info,{atom,loop_sources},{atom,mixed},1}.
  {label,16}.
    {call_only,1,{f,22}}. % '-mixed/1-lc$^0/1-0-'/1


{function, module_info, 0, 18}.
  {label,17}.
    {line,[]}.
    {func_info,{atom,loop_sources},{atom,module_info},0}.
  {label,18}.
    {move,{atom,loop_sources},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 20}.
  {label,19}.
    {line,[]}.
    {func_info,{atom,loop_sources},{atom,module_info},1}.
  {label,20}.
    {move,{x,0},{x,1}}.
    {move,{atom,loop_sources},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-mixed/1-lc$^0/1-0-', 1, 22}.
  {label,21}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2524/next-probe/loop_sources.erl",
                     10}]}.
    {func_info,{atom,loop_sources},{atom,'-mixed/1-lc$^0/1-0-'},1}.
  {label,22}.
    {test,is_nonempty_list,{f,23},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call,1,{f,8}}. % pair/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[y]}}}}]}}.
    {swap,{y,0},{x,0}}.
    {call,1,{f,22}}. % '-mixed/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[y]}}},
                                  nil}}]}}.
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


{function, '-open/1-lc$^0/1-0-', 1, 26}.
  {label,25}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2524/next-probe/loop_sources.erl",
                     7}]}.
    {func_info,{atom,loop_sources},{atom,'-open/1-lc$^0/1-0-'},1}.
  {label,26}.
    {test,is_nonempty_list,{f,27},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call,1,{f,8}}. % pair/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[y]}}}}]}}.
    {swap,{y,0},{x,0}}.
    {call,1,{f,26}}. % '-open/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[y]}}},
                                  nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,27}.
    {test,is_nil,{f,28},[{x,0}]}.
    return.
  {label,28}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-project/1-lc$^0/1-0-', 1, 30}.
  {label,29}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2524/next-probe/loop_sources.erl",
                     5}]}.
    {func_info,{atom,loop_sources},{atom,'-project/1-lc$^0/1-0-'},1}.
  {label,30}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,31},[{x,0}]}.
    {allocate,1,1}.
    {get_list,{x,0},{x,0},{y,0}}.
    {call,1,{f,8}}. % pair/1
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{1 => {t_atom,[y]}}}}]}}.
    {swap,{y,0},{x,0}}.
    {call,1,{f,30}}. % '-project/1-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},
                   [{type,{t_list,{t_tuple,2,true,#{1 => {t_atom,[y]}}},
                                  nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,31}.
    return.
