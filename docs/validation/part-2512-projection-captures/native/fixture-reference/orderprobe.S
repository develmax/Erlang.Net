{module, orderprobe}.  %% version = 0

{exports, [{head,2},
           {module_info,0},
           {module_info,1},
           {nested,4},
           {plain,4},
           {step,3},
           {step2,3}]}.

{attributes, []}.

{labels, 39}.


{function, head, 2, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2513/orderprobe.erl",
                     3}]}.
    {func_info,{atom,orderprobe},{atom,head},2}.
  {label,2}.
    {test,is_tuple,{f,1},[{x,1}]}.
    {test,test_arity,{f,1},[{x,1},3]}.
    {test_heap,{alloc,[{words,4},{floats,0},{funs,1}]},2}.
    {get_tuple_element,{x,1},0,{x,2}}.
    {get_tuple_element,{x,1},1,{x,3}}.
    {get_tuple_element,{x,1},2,{x,1}}.
    {make_fun3,{f,38},0,0,{x,0},{list,[{x,0},{x,1},{x,3},{x,2}]}}.
    return.


{function, step, 3, 4}.
  {label,3}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2513/orderprobe.erl",
                     4}]}.
    {func_info,{atom,orderprobe},{atom,step},3}.
  {label,4}.
    {test,is_tuple,{f,5},[{x,1}]}.
    {test,test_arity,{f,5},[{x,1},2]}.
    {test_heap,{alloc,[{words,4},{floats,0},{funs,1}]},3}.
    {get_tuple_element,{x,1},0,{x,3}}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {make_fun3,{f,36},0,0,{x,0},{list,[{x,0},{x,2},{x,1},{x,3}]}}.
    return.
  {label,5}.
    {badmatch,{x,1}}.


{function, step2, 3, 7}.
  {label,6}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2513/orderprobe.erl",
                     5}]}.
    {func_info,{atom,orderprobe},{atom,step2},3}.
  {label,7}.
    {test,is_tuple,{f,8},[{x,1}]}.
    {test,test_arity,{f,8},[{x,1},2]}.
    {test_heap,{alloc,[{words,4},{floats,0},{funs,1}]},3}.
    {get_tuple_element,{x,1},0,{x,3}}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {make_fun3,{f,34},0,0,{x,0},{list,[{x,0},{x,2},{x,1},{x,3}]}}.
    return.
  {label,8}.
    {badmatch,{x,1}}.


{function, nested, 4, 10}.
  {label,9}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2513/orderprobe.erl",
                     6}]}.
    {func_info,{atom,orderprobe},{atom,nested},4}.
  {label,10}.
    {select_val,{x,3},{f,14},{list,[{atom,first},{f,12},{atom,last},{f,11}]}}.
  {label,11}.
    {test,is_tuple,{f,13},[{x,1}]}.
    {test,test_arity,{f,13},[{x,1},2]}.
    {test_heap,{alloc,[{words,7},{floats,0},{funs,1}]},3}.
    {get_tuple_element,{x,1},0,{x,3}}.
    {get_tuple_element,{x,1},1,{x,1}}.
    {make_fun3,{f,32},0,0,{x,0},{list,[{x,0},{x,2},{x,1},{x,3}]}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.
  {label,12}.
    {test_heap,{alloc,[{words,6},{floats,0},{funs,1}]},3}.
    {make_fun3,{f,30},0,0,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.
  {label,13}.
    {badmatch,{x,1}}.
  {label,14}.
    {case_end,{x,3}}.


{function, plain, 4, 16}.
  {label,15}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2513/orderprobe.erl",
                     7}]}.
    {func_info,{atom,orderprobe},{atom,plain},4}.
  {label,16}.
    {select_val,{x,3},{f,20},{list,[{atom,first},{f,18},{atom,last},{f,17}]}}.
  {label,17}.
    {test,is_tuple,{f,19},[{x,1}]}.
    {test,test_arity,{f,19},[{x,1},3]}.
    {test_heap,{alloc,[{words,8},{floats,0},{funs,1}]},3}.
    {get_tuple_element,{x,1},0,{x,3}}.
    {get_tuple_element,{x,1},1,{x,4}}.
    {get_tuple_element,{x,1},2,{x,1}}.
    {make_fun3,{f,28},0,0,{x,0},{list,[{x,0},{x,2},{x,1},{x,4},{x,3}]}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.
  {label,18}.
    {test_heap,{alloc,[{words,6},{floats,0},{funs,1}]},3}.
    {make_fun3,{f,26},0,0,{x,0},{list,[{x,0},{x,1},{x,2}]}}.
    {put_tuple2,{x,0},{list,[{atom,ok},{x,0}]}}.
    return.
  {label,19}.
    {badmatch,{x,1}}.
  {label,20}.
    {case_end,{x,3}}.


{function, module_info, 0, 22}.
  {label,21}.
    {line,[]}.
    {func_info,{atom,orderprobe},{atom,module_info},0}.
  {label,22}.
    {move,{atom,orderprobe},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 24}.
  {label,23}.
    {line,[]}.
    {func_info,{atom,orderprobe},{atom,module_info},1}.
  {label,24}.
    {move,{x,0},{x,1}}.
    {move,{atom,orderprobe},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-plain/4-fun-0-', 3, 26}.
  {label,25}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2513/orderprobe.erl",
                     7}]}.
    {func_info,{atom,orderprobe},{atom,'-plain/4-fun-0-'},3}.
  {label,26}.
    {allocate,0,3}.
    {move,{atom,join},{x,3}}.
    {swap,{x,2},{x,1}}.
    {swap,{x,0},{x,2}}.
    {apply_last,2,0}.


{function, '-plain/4-fun-1-', 5, 28}.
  {label,27}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2513/orderprobe.erl",
                     7}]}.
    {func_info,{atom,orderprobe},{atom,'-plain/4-fun-1-'},5}.
  {label,28}.
    {allocate,0,5}.
    {move,{atom,join},{x,5}}.
    {swap,{x,1},{x,3}}.
    {swap,{x,0},{x,4}}.
    {apply_last,4,0}.


{function, '-nested/4-fun-0-', 3, 30}.
  {label,29}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2513/orderprobe.erl",
                     6}]}.
    {func_info,{atom,orderprobe},{atom,'-nested/4-fun-0-'},3}.
  {label,30}.
    {allocate,0,3}.
    {move,{atom,join},{x,3}}.
    {swap,{x,2},{x,1}}.
    {swap,{x,0},{x,2}}.
    {apply_last,2,0}.


{function, '-nested/4-fun-1-', 4, 32}.
  {label,31}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2513/orderprobe.erl",
                     6}]}.
    {func_info,{atom,orderprobe},{atom,'-nested/4-fun-1-'},4}.
  {label,32}.
    {allocate,0,4}.
    {move,{atom,join},{x,4}}.
    {swap,{x,1},{x,2}}.
    {swap,{x,0},{x,3}}.
    {apply_last,3,0}.


{function, '-step2/3-fun-0-', 4, 34}.
  {label,33}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2513/orderprobe.erl",
                     5}]}.
    {func_info,{atom,orderprobe},{atom,'-step2/3-fun-0-'},4}.
  {label,34}.
    {allocate,0,4}.
    {move,{atom,join},{x,4}}.
    {swap,{x,1},{x,2}}.
    {swap,{x,0},{x,3}}.
    {apply_last,3,0}.


{function, '-step/3-fun-0-', 4, 36}.
  {label,35}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2513/orderprobe.erl",
                     4}]}.
    {func_info,{atom,orderprobe},{atom,'-step/3-fun-0-'},4}.
  {label,36}.
    {allocate,0,4}.
    {move,{atom,join},{x,4}}.
    {swap,{x,1},{x,2}}.
    {swap,{x,0},{x,3}}.
    {apply_last,3,0}.


{function, '-head/2-fun-0-', 5, 38}.
  {label,37}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2513/orderprobe.erl",
                     3}]}.
    {func_info,{atom,orderprobe},{atom,'-head/2-fun-0-'},5}.
  {label,38}.
    {allocate,0,5}.
    {swap,{x,4},{x,1}}.
    {swap,{x,2},{x,4}}.
    {swap,{x,0},{x,2}}.
    {apply_last,3,0}.
