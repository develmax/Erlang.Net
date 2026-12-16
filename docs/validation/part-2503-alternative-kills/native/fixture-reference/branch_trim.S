{module, branch_trim}.  %% version = 0

{exports, [{keep,1},{module_info,0},{module_info,1},{run,1}]}.

{attributes, []}.

{labels, 12}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2503/next-probe/branch_trim.erl",
                     3}]}.
    {func_info,{atom,branch_trim},{atom,run},1}.
  {label,2}.
    {allocate,2,1}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,0},{y,1}}.
    {move,{literal,[a]},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2503/next-probe/branch_trim.erl",
                     4}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {move,{y,1},{x,1}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2503/next-probe/branch_trim.erl",
                     5}]}.
    {call_ext,2,{extfunc,lists,append,2}}.
    {move,{x,0},{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{atom,b},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2503/next-probe/branch_trim.erl",
                     6}]}.
    {call_ext,2,{extfunc,lists,member,2}}.
    {test,is_eq_exact,{f,3},[{x,0},{atom,true}]}.
    {move,{y,0},{x,0}}.
    {deallocate,2}.
    return.
  {label,3}.
    {trim,1,1}.
    {move,{literal,[b,a]},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2503/next-probe/branch_trim.erl",
                     9}]}.
    {call_ext,1,{extfunc,lists,sort,1}}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {move,{y,0},{x,1}}.
    {init_yregs,{list,[{y,0}]}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2503/next-probe/branch_trim.erl",
                     10}]}.
    {call_ext,2,{extfunc,lists,append,2}}.
    {move,{x,0},{y,0}}.
    {move,{x,0},{x,1}}.
    {move,{atom,b},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2503/next-probe/branch_trim.erl",
                     11}]}.
    {call_ext,2,{extfunc,lists,member,2}}.
    {test,is_eq_exact,{f,4},[{x,0},{atom,true}]}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,4}.
    {badmatch,{atom,false}}.


{function, keep, 1, 6}.
  {label,5}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2503/next-probe/branch_trim.erl",
                     14}]}.
    {func_info,{atom,branch_trim},{atom,keep},1}.
  {label,6}.
    {allocate_heap,2,2,1}.
    {move,{x,0},{y,1}}.
    {put_list,{atom,a},{x,0},{y,0}}.
    {move,{y,0},{x,1}}.
    {move,{atom,b},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2503/next-probe/branch_trim.erl",
                     16}]}.
    {call_ext,2,{extfunc,lists,member,2}}.
    {test,is_eq_exact,{f,7},[{x,0},{atom,true}]}.
    {move,{y,0},{x,0}}.
    {deallocate,2}.
    return.
  {label,7}.
    {move,{y,0},{x,0}}.
    {trim,1,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2503/next-probe/branch_trim.erl",
                     18}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {move,{y,0},{x,1}}.
    {call_ext_last,2,{extfunc,lists,append,2},1}.


{function, module_info, 0, 9}.
  {label,8}.
    {line,[]}.
    {func_info,{atom,branch_trim},{atom,module_info},0}.
  {label,9}.
    {move,{atom,branch_trim},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 11}.
  {label,10}.
    {line,[]}.
    {func_info,{atom,branch_trim},{atom,module_info},1}.
  {label,11}.
    {move,{x,0},{x,1}}.
    {move,{atom,branch_trim},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
