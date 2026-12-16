{module, dispatch_cycles}.  %% version = 0

{exports, [{closure,2},
           {delayed,2},
           {dynamic,3},
           {module_info,0},
           {module_info,1},
           {route,3},
           {run,2}]}.

{attributes, []}.

{labels, 19}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2511/next-probe/dispatch_cycles.erl",
                     3}]}.
    {func_info,{atom,dispatch_cycles},{atom,run},2}.
  {label,2}.
    {test,is_eq_exact,{f,3},[{x,0},{atom,internal}]}.
    {gc_bif,abs,{f,0},2,[{x,1}],{x,0}}.
    return.
  {label,3}.
    {allocate,0,2}.
    {move,{atom,abs},{x,2}}.
    {swap,{x,0},{x,1}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2511/next-probe/dispatch_cycles.erl",
                     4}]}.
    {apply_last,1,0}.


{function, route, 3, 5}.
  {label,4}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2511/next-probe/dispatch_cycles.erl",
                     5}]}.
    {func_info,{atom,dispatch_cycles},{atom,route},3}.
  {label,5}.
    {test,is_eq_exact,{f,6},[{x,0},{atom,internal}]}.
    {move,{x,1},{x,0}}.
    {move,{x,2},{x,1}}.
    {call_ext_only,2,{extfunc,lists,append,2}}.
  {label,6}.
    {allocate,0,3}.
    {move,{atom,append},{x,3}}.
    {swap,{x,2},{x,1}}.
    {swap,{x,0},{x,2}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2511/next-probe/dispatch_cycles.erl",
                     6}]}.
    {apply_last,2,0}.


{function, dynamic, 3, 8}.
  {label,7}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2511/next-probe/dispatch_cycles.erl",
                     7}]}.
    {func_info,{atom,dispatch_cycles},{atom,dynamic},3}.
  {label,8}.
    {allocate,0,3}.
    {swap,{x,1},{x,2}}.
    {swap,{x,0},{x,1}}.
    {apply_last,1,0}.


{function, delayed, 2, 10}.
  {label,9}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2511/next-probe/dispatch_cycles.erl",
                     8}]}.
    {func_info,{atom,dispatch_cycles},{atom,delayed},2}.
  {label,10}.
    {bif,hd,{f,0},[{x,1}],{x,1}}.
    {allocate,0,2}.
    {move,{atom,abs},{x,2}}.
    {swap,{x,0},{x,1}}.
    {apply_last,1,0}.


{function, closure, 2, 12}.
  {label,11}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2511/next-probe/dispatch_cycles.erl",
                     9}]}.
    {func_info,{atom,dispatch_cycles},{atom,closure},2}.
  {label,12}.
    {test_heap,{alloc,[{words,2},{floats,0},{funs,1}]},2}.
    {make_fun3,{f,18},0,0,{x,0},{list,[{x,0},{x,1}]}}.
    return.


{function, module_info, 0, 14}.
  {label,13}.
    {line,[]}.
    {func_info,{atom,dispatch_cycles},{atom,module_info},0}.
  {label,14}.
    {move,{atom,dispatch_cycles},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 16}.
  {label,15}.
    {line,[]}.
    {func_info,{atom,dispatch_cycles},{atom,module_info},1}.
  {label,16}.
    {move,{x,0},{x,1}}.
    {move,{atom,dispatch_cycles},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-closure/2-fun-0-', 2, 18}.
  {label,17}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2511/next-probe/dispatch_cycles.erl",
                     9}]}.
    {func_info,{atom,dispatch_cycles},{atom,'-closure/2-fun-0-'},2}.
  {label,18}.
    {allocate,0,2}.
    {move,{atom,abs},{x,2}}.
    {swap,{x,0},{x,1}}.
    {apply_last,1,0}.
