{module, capture_origins}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{plain,3},{route,4},{run,2}]}.

{attributes, []}.

{labels, 24}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2512/next-probe/capture_origins.erl",
                     3}]}.
    {func_info,{atom,capture_origins},{atom,run},2}.
  {label,2}.
    {test,is_tuple,{f,3},[{x,1}]}.
    {test,test_arity,{f,3},[{x,1},3]}.
    {test_heap,{alloc,[{words,4},{floats,0},{funs,1}]},2}.
    {get_tuple_element,{x,1},0,{x,2}}.
    {get_tuple_element,{x,1},1,{x,3}}.
    {get_tuple_element,{x,1},2,{x,1}}.
    {make_fun3,{f,23},0,0,{x,0},{list,[{x,0},{x,1},{x,3},{x,2}]}}.
    return.
  {label,3}.
    {move,{atom,error},{x,0}}.
    return.


{function, route, 4, 5}.
  {label,4}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2512/next-probe/capture_origins.erl",
                     5}]}.
    {func_info,{atom,capture_origins},{atom,route},4}.
  {label,5}.
    {select_val,{x,3},{f,9},{list,[{atom,first},{f,7},{atom,second},{f,6}]}}.
  {label,6}.
    {test,is_tuple,{f,8},[{x,1}]}.
    {test,test_arity,{f,8},[{x,1},2]}.
    {test_heap,{alloc,[{words,13},{floats,0},{funs,1}]},3}.
    {get_tuple_element,{x,1},0,{x,3}}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {make_fun3,{f,21},0,0,{x,0},{list,[{x,0},{x,2},{x,1},{x,3}]}}.
    {put_list,{x,2},nil,{x,2}}.
    {put_list,{x,1},{x,2},{x,1}}.
    {put_list,{x,3},{x,1},{x,1}}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.
  {label,7}.
    {test_heap,{alloc,[{words,6},{floats,0},{funs,1}]},3}.
    {make_fun3,{f,19},0,0,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    {put_tuple2,{x,0},{list,[{x,0},nil]}}.
    return.
  {label,8}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2512/next-probe/capture_origins.erl",
                     9}]}.
    {badmatch,{x,1}}.
  {label,9}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2512/next-probe/capture_origins.erl",
                     6}]}.
    {case_end,{x,3}}.


{function, plain, 3, 11}.
  {label,10}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2512/next-probe/capture_origins.erl",
                     13}]}.
    {func_info,{atom,capture_origins},{atom,plain},3}.
  {label,11}.
    {test_heap,{alloc,[{words,3},{floats,0},{funs,1}]},3}.
    {make_fun3,{f,17},0,0,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    return.


{function, module_info, 0, 13}.
  {label,12}.
    {line,[]}.
    {func_info,{atom,capture_origins},{atom,module_info},0}.
  {label,13}.
    {move,{atom,capture_origins},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 15}.
  {label,14}.
    {line,[]}.
    {func_info,{atom,capture_origins},{atom,module_info},1}.
  {label,15}.
    {move,{x,0},{x,1}}.
    {move,{atom,capture_origins},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-plain/3-fun-0-', 3, 17}.
  {label,16}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2512/next-probe/capture_origins.erl",
                     13}]}.
    {func_info,{atom,capture_origins},{atom,'-plain/3-fun-0-'},3}.
  {label,17}.
    {allocate,0,3}.
    {move,{atom,append},{x,3}}.
    {swap,{x,2},{x,1}}.
    {swap,{x,0},{x,2}}.
    {apply_last,2,0}.


{function, '-route/4-fun-0-', 3, 19}.
  {label,18}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2512/next-probe/capture_origins.erl",
                     7}]}.
    {func_info,{atom,capture_origins},{atom,'-route/4-fun-0-'},3}.
  {label,19}.
    {allocate_heap,0,4,3}.
    {put_list,{x,2},nil,{x,2}}.
    {put_list,{x,1},nil,{x,1}}.
    {move,{atom,append},{x,3}}.
    {swap,{x,0},{x,2}}.
    {apply_last,2,0}.


{function, '-route/4-fun-1-', 4, 21}.
  {label,20}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2512/next-probe/capture_origins.erl",
                     10}]}.
    {func_info,{atom,capture_origins},{atom,'-route/4-fun-1-'},4}.
  {label,21}.
    {allocate,0,4}.
    {move,{atom,append},{x,4}}.
    {swap,{x,1},{x,2}}.
    {swap,{x,0},{x,3}}.
    {apply_last,3,0}.


{function, '-run/2-fun-0-', 5, 23}.
  {label,22}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2512/next-probe/capture_origins.erl",
                     3}]}.
    {func_info,{atom,capture_origins},{atom,'-run/2-fun-0-'},5}.
  {label,23}.
    {allocate,0,5}.
    {swap,{x,4},{x,1}}.
    {swap,{x,2},{x,4}}.
    {swap,{x,0},{x,2}}.
    {apply_last,3,0}.
