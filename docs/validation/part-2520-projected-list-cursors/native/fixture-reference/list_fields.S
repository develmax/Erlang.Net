{module, list_fields}.  %% version = 0

{exports, [{first,1},
           {module_info,0},
           {module_info,1},
           {open,1},
           {retain,1},
           {second,1}]}.

{attributes, []}.

{labels, 25}.


{function, first, 1, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2520-b/next-probe/list_fields.erl",
                     4}]}.
    {func_info,{atom,list_fields},{atom,first},1}.
  {label,2}.
    {allocate,0,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2520-b/next-probe/list_fields.erl",
                     5}]}.
    {call,1,{f,16}}. % unwrap/1
    {test,is_tagged_tuple,{f,3},[{x,0},3,{atom,tag}]}.
    {get_tuple_element,{x,0},2,{x,1}}.
    {test,is_nonempty_list,{f,3},[{x,1}]}.
    {get_list,{x,1},{x,2},{x,1}}.
    {test,is_nonempty_list,{f,3},[{x,1}]}.
    {get_tl,{x,1},{x,1}}.
    {test,is_nil,{f,3},[{x,1}]}.
    {move,{x,2},{x,0}}.
    {deallocate,0}.
    return.
  {label,3}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2520-b/next-probe/list_fields.erl",
                     7}]}.
    {call,1,{f,19}}. % data/1
    {test,is_tagged_tuple,{f,4},[{x,0},3,{atom,pair}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {deallocate,0}.
    return.
  {label,4}.
    {badrecord,{x,0}}.


{function, second, 1, 6}.
  {label,5}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2520-b/next-probe/list_fields.erl",
                     9}]}.
    {func_info,{atom,list_fields},{atom,second},1}.
  {label,6}.
    {allocate,0,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2520-b/next-probe/list_fields.erl",
                     10}]}.
    {call,1,{f,16}}. % unwrap/1
    {test,is_tagged_tuple,{f,7},[{x,0},3,{atom,tag}]}.
    {get_tuple_element,{x,0},2,{x,1}}.
    {test,is_nonempty_list,{f,7},[{x,1}]}.
    {get_tl,{x,1},{x,1}}.
    {test,is_nonempty_list,{f,7},[{x,1}]}.
    {get_list,{x,1},{x,2},{x,1}}.
    {test,is_nil,{f,7},[{x,1}]}.
    {move,{x,2},{x,0}}.
    {deallocate,0}.
    return.
  {label,7}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2520-b/next-probe/list_fields.erl",
                     12}]}.
    {call,1,{f,19}}. % data/1
    {test,is_tagged_tuple,{f,8},[{x,0},3,{atom,pair}]}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {deallocate,0}.
    return.
  {label,8}.
    {badrecord,{x,0}}.


{function, retain, 1, 10}.
  {label,9}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2520-b/next-probe/list_fields.erl",
                     14}]}.
    {func_info,{atom,list_fields},{atom,retain},1}.
  {label,10}.
    {allocate,0,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2520-b/next-probe/list_fields.erl",
                     15}]}.
    {call,1,{f,16}}. % unwrap/1
    {test,is_tagged_tuple,{f,11},[{x,0},3,{atom,tag}]}.
    {get_tuple_element,{x,0},2,{x,1}}.
    {test,is_nonempty_list,{f,11},[{x,1}]}.
    {get_list,{x,1},{x,2},{x,3}}.
    {test,is_nonempty_list,{f,11},[{x,3}]}.
    {get_list,{x,3},{x,4},{x,3}}.
    {test,is_nil,{f,11},[{x,3}]}.
    {test,is_eq_exact,{f,11},[{x,4},{x,2}]}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{x,2},{x,1}]}}.
    {deallocate,0}.
    return.
  {label,11}.
    {deallocate,0}.
    return.


{function, open, 1, 13}.
  {label,12}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2520-b/next-probe/list_fields.erl",
                     19}]}.
    {func_info,{atom,list_fields},{atom,open},1}.
  {label,13}.
    {allocate,0,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2520-b/next-probe/list_fields.erl",
                     20}]}.
    {call,1,{f,16}}. % unwrap/1
    {test,is_tagged_tuple,{f,14},[{x,0},3,{atom,tag}]}.
    {get_tuple_element,{x,0},2,{x,1}}.
    {test,is_nonempty_list,{f,14},[{x,1}]}.
    {test_heap,3,2}.
    {get_list,{x,1},{x,0},{x,1}}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    {deallocate,0}.
    return.
  {label,14}.
    {deallocate,0}.
    return.


{function, unwrap, 1, 16}.
  {label,15}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2520-b/next-probe/list_fields.erl",
                     24}]}.
    {func_info,{atom,list_fields},{atom,unwrap},1}.
  {label,16}.
    {test,is_tagged_tuple,{f,17},[{x,0},2,{atom,wrapper}]}.
    {get_tuple_element,{x,0},1,{x,0}}.
    return.
  {label,17}.
    return.


{function, data, 1, 19}.
  {label,18}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2520-b/next-probe/list_fields.erl",
                     26}]}.
    {func_info,{atom,list_fields},{atom,data},1}.
  {label,19}.
    {test,is_tagged_tuple,{f,20},[{x,0},3,{atom,tag}]}.
    {move,{literal,{pair,fallback,other}},{x,0}}.
    return.
  {label,20}.
    return.


{function, module_info, 0, 22}.
  {label,21}.
    {line,[]}.
    {func_info,{atom,list_fields},{atom,module_info},0}.
  {label,22}.
    {move,{atom,list_fields},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 24}.
  {label,23}.
    {line,[]}.
    {func_info,{atom,list_fields},{atom,module_info},1}.
  {label,24}.
    {move,{x,0},{x,1}}.
    {move,{atom,list_fields},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
