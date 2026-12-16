{module, deferred_payload}.  %% version = 0

{exports, [{keep,2},{module_info,0},{module_info,1},{run,2}]}.

{attributes, []}.

{labels, 9}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2530/probe-two/deferred_payload.erl",
                     3}]}.
    {func_info,{atom,deferred_payload},{atom,run},2}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,1},2,{atom,ready}]}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{atom,before},{x,1}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2530/probe-two/deferred_payload.erl",
                     4}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {get_tuple_element,{y,0},1,{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2530/probe-two/deferred_payload.erl",
                     5}]}.
    {bs_create_bin,{f,0},
                   0,1,8,
                   {x,1},
                   {list,[{atom,append},
                          1,8,nil,
                          {x,0},
                          {atom,all},
                          {atom,string},
                          0,8,nil,
                          {string,<<7>>},
                          {integer,1}]}}.
    {trim,1,1}.
    {move,{y,0},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2530/probe-two/deferred_payload.erl",
                     6}]}.
    {call_ext,1,{extfunc,erlang,atom_to_list,1}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2530/probe-two/deferred_payload.erl",
                     7}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {move,{x,0},{x,1}}.
    {move,{y,0},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {move,{y,0},{x,0}}.
    {deallocate,1}.
    return.


{function, keep, 2, 4}.
  {label,3}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2530/probe-two/deferred_payload.erl",
                     9}]}.
    {func_info,{atom,deferred_payload},{atom,keep},2}.
  {label,4}.
    {test,is_tagged_tuple,{f,3},[{x,1},2,{atom,ready}]}.
    {allocate,2,2}.
    {move,{x,1},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{atom,before},{x,1}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2530/probe-two/deferred_payload.erl",
                     10}]}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {get_tuple_element,{y,0},1,{y,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2530/probe-two/deferred_payload.erl",
                     11}]}.
    {bs_create_bin,{f,0},
                   0,0,8,
                   {x,1},
                   {list,[{atom,append},
                          1,8,nil,
                          {y,0},
                          {atom,all},
                          {atom,string},
                          0,8,nil,
                          {string,<<7>>},
                          {integer,1}]}}.
    {move,{y,1},{x,0}}.
    {call_ext,2,{extfunc,erlang,put,2}}.
    {test_heap,3,0}.
    {put_tuple2,{x,0},{list,[{y,1},{y,0}]}}.
    {deallocate,2}.
    return.


{function, module_info, 0, 6}.
  {label,5}.
    {line,[]}.
    {func_info,{atom,deferred_payload},{atom,module_info},0}.
  {label,6}.
    {move,{atom,deferred_payload},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 8}.
  {label,7}.
    {line,[]}.
    {func_info,{atom,deferred_payload},{atom,module_info},1}.
  {label,8}.
    {move,{x,0},{x,1}}.
    {move,{atom,deferred_payload},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
