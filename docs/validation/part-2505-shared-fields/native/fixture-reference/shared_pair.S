{module, shared_pair}.  %% version = 0

{exports, [{keep,3},{module_info,0},{module_info,1},{more,3},{run,3}]}.

{attributes, []}.

{labels, 16}.


{function, run, 3, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2505/pair-variants/shared_pair.erl",
                     4}]}.
    {func_info,{atom,shared_pair},{atom,run},3}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,0},4,{atom,box}]}.
    {get_tuple_element,{x,0},1,{x,3}}.
    {get_tuple_element,{x,0},2,{x,4}}.
    {get_tuple_element,{x,0},3,{x,0}}.
    {test,is_eq_exact,{f,3},[{x,0},{literal,"active"}]}.
    {test,is_eq_exact,{f,3},[{x,2},{atom,false}]}.
    {allocate,2,5}.
    {move,{x,3},{y,0}}.
    {move,{x,4},{y,1}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2505/pair-variants/shared_pair.erl",
                     5}]}.
    {call_ext,1,{extfunc,lists,sum,1}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{x,2}}.
    {move,{y,0},{x,0}}.
    {call_ext_last,3,{extfunc,lists,sublist,3},2}.
  {label,3}.
    {move,{x,4},{x,1}}.
    {move,{x,3},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2505/pair-variants/shared_pair.erl",
                     6}]}.
    {call_ext_only,2,{extfunc,lists,append,2}}.


{function, keep, 3, 5}.
  {label,4}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2505/pair-variants/shared_pair.erl",
                     7}]}.
    {func_info,{atom,shared_pair},{atom,keep},3}.
  {label,5}.
    {test,is_tagged_tuple,{f,4},[{x,0},4,{atom,box}]}.
    {get_tuple_element,{x,0},1,{x,3}}.
    {get_tuple_element,{x,0},2,{x,4}}.
    {get_tuple_element,{x,0},3,{x,0}}.
    {test,is_eq_exact,{f,6},[{x,0},{literal,"active"}]}.
    {test,is_eq_exact,{f,6},[{x,2},{atom,false}]}.
    {test,is_eq_exact,{f,6},[{x,4},{x,3}]}.
    {allocate,1,4}.
    {move,{x,3},{y,0}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2505/pair-variants/shared_pair.erl",
                     8}]}.
    {call_ext,1,{extfunc,lists,sum,1}}.
    {move,{integer,1},{x,1}}.
    {move,{x,0},{x,2}}.
    {move,{y,0},{x,0}}.
    {call_ext_last,3,{extfunc,lists,sublist,3},1}.
  {label,6}.
    {move,{x,4},{x,1}}.
    {move,{x,3},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2505/pair-variants/shared_pair.erl",
                     9}]}.
    {call_ext_only,2,{extfunc,lists,append,2}}.


{function, more, 3, 8}.
  {label,7}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2505/pair-variants/shared_pair.erl",
                     10}]}.
    {func_info,{atom,shared_pair},{atom,more},3}.
  {label,8}.
    {test,is_ne_exact,{f,9},[{x,1},{literal,<<>>}]}.
    {test,is_nil,{f,10},[{x,1}]}.
  {label,9}.
    {move,{atom,empty},{x,0}}.
    return.
  {label,10}.
    {test,is_tagged_tuple,{f,7},[{x,0},4,{atom,box}]}.
    {get_tuple_element,{x,0},1,{x,3}}.
    {get_tuple_element,{x,0},2,{x,4}}.
    {get_tuple_element,{x,0},3,{x,0}}.
    {test,is_eq_exact,{f,11},[{x,0},{literal,"active"}]}.
    {test,is_eq_exact,{f,11},[{x,2},{atom,false}]}.
    {allocate,2,5}.
    {move,{x,3},{y,0}}.
    {move,{x,4},{y,1}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2505/pair-variants/shared_pair.erl",
                     13}]}.
    {call_ext,1,{extfunc,lists,sum,1}}.
    {move,{y,1},{x,1}}.
    {move,{x,0},{x,2}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2505/pair-variants/shared_pair.erl",
                     14}]}.
    {call_ext_last,3,{extfunc,lists,sublist,3},2}.
  {label,11}.
    {move,{x,1},{x,2}}.
    {move,{x,4},{x,1}}.
    {move,{x,3},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2505/pair-variants/shared_pair.erl",
                     15}]}.
    {call_ext_only,3,{extfunc,lists,sublist,3}}.


{function, module_info, 0, 13}.
  {label,12}.
    {line,[]}.
    {func_info,{atom,shared_pair},{atom,module_info},0}.
  {label,13}.
    {move,{atom,shared_pair},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 15}.
  {label,14}.
    {line,[]}.
    {func_info,{atom,shared_pair},{atom,module_info},1}.
  {label,15}.
    {move,{x,0},{x,1}}.
    {move,{atom,shared_pair},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
