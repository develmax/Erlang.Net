{module, bit_parts}.  %% version = 0

{exports, [{dual,0},{keep,0},{module_info,0},{module_info,1},{run,0}]}.

{attributes, []}.

{labels, 13}.


{function, run, 0, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2508/next-probe/bit_parts.erl",
                     3}]}.
    {func_info,{atom,bit_parts},{atom,run},0}.
  {label,2}.
    {allocate,0,0}.
    {move,{atom,a},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2508/next-probe/bit_parts.erl",
                     4}]}.
    {call,1,{f,8}}. % next/1
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2508/next-probe/bit_parts.erl",
                     5}]}.
    {gc_bif,'bsr',{f,0},1,[{x,0},{integer,10}],{x,1}}.
    {gc_bif,'band',{f,0},2,[{tr,{x,1},{t_integer,any}},{integer,31}],{x,1}}.
    {gc_bif,'bsr',{f,0},2,[{tr,{x,0},{t_integer,any}},{integer,5}],{x,2}}.
    {gc_bif,'band',{f,0},3,[{tr,{x,2},{t_integer,any}},{integer,31}],{x,2}}.
    {gc_bif,'band',{f,0},3,[{tr,{x,0},{t_integer,any}},{integer,31}],{x,0}}.
    {test_heap,6,3}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{x,2},{x,0},{x,0}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,0}.
    return.


{function, dual, 0, 4}.
  {label,3}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2508/next-probe/bit_parts.erl",
                     6}]}.
    {func_info,{atom,bit_parts},{atom,dual},0}.
  {label,4}.
    {allocate,1,0}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{atom,a},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2508/next-probe/bit_parts.erl",
                     7}]}.
    {call,1,{f,8}}. % next/1
    {move,{x,0},{y,0}}.
    {move,{atom,b},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2508/next-probe/bit_parts.erl",
                     8}]}.
    {call,1,{f,8}}. % next/1
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2508/next-probe/bit_parts.erl",
                     9}]}.
    {gc_bif,'bsr',{f,0},1,[{x,0},{integer,8}],{x,1}}.
    {gc_bif,'band',{f,0},2,[{tr,{x,1},{t_integer,any}},{integer,255}],{x,1}}.
    {gc_bif,'band',{f,0},2,[{tr,{x,0},{t_integer,any}},{integer,255}],{x,0}}.
    {gc_bif,'bsr',{f,0},2,[{y,0},{integer,4}],{x,2}}.
    {gc_bif,'band',{f,0},3,[{tr,{x,2},{t_integer,any}},{integer,15}],{x,2}}.
    {gc_bif,'band',{f,0},3,[{tr,{y,0},{t_integer,any}},{integer,15}],{x,3}}.
    {test_heap,8,4}.
    {put_list,{x,3},nil,{x,3}}.
    {put_list,{x,2},{x,3},{x,2}}.
    {put_list,{x,0},{x,2},{x,0}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,1}.
    return.


{function, keep, 0, 6}.
  {label,5}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2508/next-probe/bit_parts.erl",
                     10}]}.
    {func_info,{atom,bit_parts},{atom,keep},0}.
  {label,6}.
    {allocate,0,0}.
    {move,{atom,a},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2508/next-probe/bit_parts.erl",
                     11}]}.
    {call,1,{f,8}}. % next/1
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2508/next-probe/bit_parts.erl",
                     12}]}.
    {gc_bif,'bsr',{f,0},1,[{x,0},{integer,8}],{x,1}}.
    {gc_bif,'band',{f,0},2,[{tr,{x,1},{t_integer,any}},{integer,255}],{x,1}}.
    {gc_bif,'band',{f,0},2,[{tr,{x,0},{t_integer,any}},{integer,255}],{x,2}}.
    {test_heap,6,3}.
    {put_list,{x,0},nil,{x,0}}.
    {put_list,{x,2},{x,0},{x,0}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {deallocate,0}.
    return.


{function, next, 1, 8}.
  {label,7}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2508/next-probe/bit_parts.erl",
                     13}]}.
    {func_info,{atom,bit_parts},{atom,next},1}.
  {label,8}.
    {'%',{var_info,{x,0},[{type,{t_atom,[a,b]}}]}}.
    {allocate_heap,1,2,1}.
    {move,{x,0},{y,0}}.
    {bif,get,{f,0},[{atom,order}],{x,0}}.
    {put_list,{y,0},{x,0},{x,1}}.
    {move,{atom,order},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {bif,get,{f,0},[{tr,{y,0},{t_atom,[a,b]}}],{x,0}}.
    {deallocate,1}.
    return.


{function, module_info, 0, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,bit_parts},{atom,module_info},0}.
  {label,10}.
    {move,{atom,bit_parts},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,bit_parts},{atom,module_info},1}.
  {label,12}.
    {move,{x,0},{x,1}}.
    {move,{atom,bit_parts},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
