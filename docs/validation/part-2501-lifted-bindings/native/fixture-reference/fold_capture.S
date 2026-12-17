{module, fold_capture}.  %% version = 0

{exports, [{keep,3},{module_info,0},{module_info,1},{plain,3},{run,3}]}.

{attributes, []}.

{labels, 17}.


{function, run, 3, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2501/fold-probe/fold_capture.erl",
                     3}]}.
    {func_info,{atom,fold_capture},{atom,run},3}.
  {label,2}.
    {test_heap,{alloc,[{words,1},{floats,0},{funs,1}]},3}.
    {make_fun3,{f,16},0,0,{x,2},{list,[{x,2}]}}.
    {'%',{var_info,{x,2},[{fun_type,{t_map,any,any}}]}}.
    {swap,{x,0},{x,2}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2501/fold-probe/fold_capture.erl",
                     4}]}.
    {call_ext_only,3,{extfunc,lists,foldl,3}}.


{function, keep, 3, 4}.
  {label,3}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2501/fold-probe/fold_capture.erl",
                     5}]}.
    {func_info,{atom,fold_capture},{atom,keep},3}.
  {label,4}.
    {test_heap,{alloc,[{words,1},{floats,0},{funs,1}]},3}.
    {make_fun3,{f,14},0,0,{x,2},{list,[{x,2}]}}.
    {'%',{var_info,{x,2},[{fun_type,{t_map,any,any}}]}}.
    {swap,{x,0},{x,2}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2501/fold-probe/fold_capture.erl",
                     6}]}.
    {call_ext_only,3,{extfunc,lists,foldl,3}}.


{function, plain, 3, 6}.
  {label,5}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2501/fold-probe/fold_capture.erl",
                     7}]}.
    {func_info,{atom,fold_capture},{atom,plain},3}.
  {label,6}.
    {allocate,2,3}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,0},{x,1}}.
    {move,{x,2},{x,0}}.
    {call,2,{f,8}}. % pair/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,2}}.
    {move,{y,1},{x,0}}.
    {call_ext_last,3,{extfunc,maps,put,3},2}.


{function, pair, 2, 8}.
  {label,7}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2501/fold-probe/fold_capture.erl",
                     8}]}.
    {func_info,{atom,fold_capture},{atom,pair},2}.
  {label,8}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, module_info, 0, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,fold_capture},{atom,module_info},0}.
  {label,10}.
    {move,{atom,fold_capture},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,fold_capture},{atom,module_info},1}.
  {label,12}.
    {move,{x,0},{x,1}}.
    {move,{atom,fold_capture},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-keep/3-fun-0-', 3, 14}.
  {label,13}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2501/fold-probe/fold_capture.erl",
                     6}]}.
    {func_info,{atom,fold_capture},{atom,'-keep/3-fun-0-'},3}.
  {label,14}.
    {allocate,2,3}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{x,1}}.
    {move,{x,2},{x,0}}.
    {call,2,{f,8}}. % pair/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {move,{y,0},{x,1}}.
    {move,{y,1},{x,2}}.
    {call_ext_last,3,{extfunc,maps,put,3},2}.


{function, '-run/3-fun-0-', 3, 16}.
  {label,15}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2501/fold-probe/fold_capture.erl",
                     4}]}.
    {func_info,{atom,fold_capture},{atom,'-run/3-fun-0-'},3}.
  {label,16}.
    {allocate,2,3}.
    {move,{x,0},{y,0}}.
    {move,{x,1},{y,1}}.
    {move,{x,0},{x,1}}.
    {move,{x,2},{x,0}}.
    {call,2,{f,8}}. % pair/2
    {'%',{var_info,{x,0},[{type,{t_tuple,2,true,#{}}}]}}.
    {move,{x,0},{x,1}}.
    {move,{y,1},{x,2}}.
    {move,{y,0},{x,0}}.
    {call_ext_last,3,{extfunc,maps,put,3},2}.
