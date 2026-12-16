{module, prefix_result}.  %% version = 0

{exports, [{keep,1},{module_info,0},{module_info,1},{run,1}]}.

{attributes, []}.

{labels, 13}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2500/next-probe/prefix_result.erl",
                     3}]}.
    {func_info,{atom,prefix_result},{atom,run},1}.
  {label,2}.
    {test_heap,{alloc,[{words,0},{floats,0},{funs,1}]},1}.
    {move,{x,0},{x,1}}.
    {make_fun3,{f,11},0,0,{x,0},{list,[]}}.
    {call_ext_only,2,{extfunc,lists,map,2}}.


{function, keep, 1, 4}.
  {label,3}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2500/next-probe/prefix_result.erl",
                     4}]}.
    {func_info,{atom,prefix_result},{atom,keep},1}.
  {label,4}.
    {bif,hd,{f,0},[{x,0}],{x,0}}.
    {test,is_nonempty_list,{f,5},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,2}}.
    {test,is_eq_exact,{f,5},[{x,1},{atom,a}]}.
    {test,is_nonempty_list,{f,5},[{x,2}]}.
    {test_heap,3,3}.
    {get_list,{x,2},{x,0},{x,1}}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.
  {label,5}.
    {badmatch,{x,0}}.


{function, module_info, 0, 7}.
  {label,6}.
    {line,[]}.
    {func_info,{atom,prefix_result},{atom,module_info},0}.
  {label,7}.
    {move,{atom,prefix_result},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 9}.
  {label,8}.
    {line,[]}.
    {func_info,{atom,prefix_result},{atom,module_info},1}.
  {label,9}.
    {move,{x,0},{x,1}}.
    {move,{atom,prefix_result},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-run/1-fun-0-', 1, 11}.
  {label,10}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2500/next-probe/prefix_result.erl",
                     3}]}.
    {func_info,{atom,prefix_result},{atom,'-run/1-fun-0-'},1}.
  {label,11}.
    {allocate,0,1}.
    {call_ext,1,{extfunc,filename,rootname,1}}.
    {test,is_nonempty_list,{f,12},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,2}}.
    {test,is_eq_exact,{f,12},[{x,1},{integer,97}]}.
    {test,is_nonempty_list,{f,12},[{x,2}]}.
    {get_list,{x,2},{x,1},{x,2}}.
    {test,is_eq_exact,{f,12},[{x,1},{integer,98}]}.
    {test,is_nonempty_list,{f,12},[{x,2}]}.
    {get_list,{x,2},{x,1},{x,2}}.
    {test,is_eq_exact,{f,12},[{x,1},{integer,95}]}.
    {move,{x,2},{x,0}}.
    {deallocate,0}.
    return.
  {label,12}.
    {badmatch,{x,0}}.
