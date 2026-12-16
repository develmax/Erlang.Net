{module, nested_predicate}.  %% version = 0

{exports, [{keep,2},{module_info,0},{module_info,1},{run,2}]}.

{attributes, []}.

{labels, 19}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2499/next-probe/nested_predicate.erl",
                     3}]}.
    {func_info,{atom,nested_predicate},{atom,run},2}.
  {label,2}.
    {test_heap,{alloc,[{words,1},{floats,0},{funs,1}]},2}.
    {make_fun3,{f,13},0,0,{x,1},{list,[{x,1}]}}.
    {'%',{var_info,{x,1},[{fun_type,{t_atom,[false,true]}}]}}.
    {swap,{x,0},{x,1}}.
    {call_ext_only,2,{extfunc,lists,filter,2}}.


{function, keep, 2, 4}.
  {label,3}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2499/next-probe/nested_predicate.erl",
                     4}]}.
    {func_info,{atom,nested_predicate},{atom,keep},2}.
  {label,4}.
    {test_heap,{alloc,[{words,1},{floats,0},{funs,1}]},2}.
    {make_fun3,{f,10},0,0,{x,1},{list,[{x,1}]}}.
    {'%',{var_info,{x,1},[{fun_type,{t_atom,[false,true]}}]}}.
    {swap,{x,0},{x,1}}.
    {call_ext_only,2,{extfunc,lists,filter,2}}.


{function, module_info, 0, 6}.
  {label,5}.
    {line,[]}.
    {func_info,{atom,nested_predicate},{atom,module_info},0}.
  {label,6}.
    {move,{atom,nested_predicate},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 8}.
  {label,7}.
    {line,[]}.
    {func_info,{atom,nested_predicate},{atom,module_info},1}.
  {label,8}.
    {move,{x,0},{x,1}}.
    {move,{atom,nested_predicate},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-keep/2-fun-0-', 2, 10}.
  {label,9}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2499/next-probe/nested_predicate.erl",
                     4}]}.
    {func_info,{atom,nested_predicate},{atom,'-keep/2-fun-0-'},2}.
  {label,10}.
    {test,is_tuple,{f,11},[{x,0}]}.
    {test,test_arity,{f,11},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,2}}.
    {test,is_tuple,{f,11},[{x,2}]}.
    {test,test_arity,{f,11},[{x,2},2]}.
    {get_tuple_element,{x,2},0,{x,3}}.
    {get_tuple_element,{x,2},1,{x,2}}.
    {test,is_eq_exact,{f,11},[{x,2},{x,3}]}.
    {bif,'=/=',{f,0},[{x,3},{x,1}],{x,0}}.
    return.
  {label,11}.
    {call_only,1,{f,16}}. % '-keep/2-inlined-0-'/1


{function, '-run/2-fun-0-', 2, 13}.
  {label,12}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2499/next-probe/nested_predicate.erl",
                     3}]}.
    {func_info,{atom,nested_predicate},{atom,'-run/2-fun-0-'},2}.
  {label,13}.
    {test,is_tuple,{f,14},[{x,0}]}.
    {test,test_arity,{f,14},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,2}}.
    {test,is_tuple,{f,14},[{x,2}]}.
    {test,test_arity,{f,14},[{x,2},2]}.
    {get_tuple_element,{x,2},0,{x,0}}.
    {bif,'=/=',{f,0},[{x,0},{x,1}],{x,0}}.
    return.
  {label,14}.
    {call_only,1,{f,18}}. % '-run/2-inlined-0-'/1


{function, '-keep/2-inlined-0-', 1, 16}.
  {label,15}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2499/next-probe/nested_predicate.erl",
                     4}]}.
    {func_info,{atom,nested_predicate},{atom,'-keep/2-inlined-0-'},1}.
  {label,16}.
    {jump,{f,15}}.


{function, '-run/2-inlined-0-', 1, 18}.
  {label,17}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2499/next-probe/nested_predicate.erl",
                     3}]}.
    {func_info,{atom,nested_predicate},{atom,'-run/2-inlined-0-'},1}.
  {label,18}.
    {jump,{f,17}}.
