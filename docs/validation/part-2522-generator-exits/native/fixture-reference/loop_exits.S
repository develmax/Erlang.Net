{module, loop_exits}.  %% version = 0

{exports, [{choose,2},{module_info,0},{module_info,1},{open,2},{run,2}]}.

{attributes, []}.

{labels, 31}.


{function, run, 2, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2522-b/next-probe/loop_exits.erl",
                     3}]}.
    {func_info,{atom,loop_exits},{atom,run},2}.
  {label,2}.
    {test_heap,4,2}.
    {put_list,{x,1},nil,{x,2}}.
    {put_list,{x,1},{x,2},{x,1}}.
    {call_only,2,{f,4}}. % choose1/2


{function, choose1, 2, 4}.
  {label,3}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2522-b/next-probe/loop_exits.erl",
                     4}]}.
    {func_info,{atom,loop_exits},{atom,choose1},2}.
  {label,4}.
    {'%',{var_info,{x,1},[{type,{t_cons,any,nil}}]}}.
    {select_val,{x,0},{f,3},{list,[{atom,false},{f,6},{atom,true},{f,5}]}}.
  {label,5}.
    {move,{x,1},{x,0}}.
    {call_only,1,{f,26}}. % '-choose1/2-lc$^0/1-0-'/1
  {label,6}.
    {move,{x,1},{x,0}}.
    {call_only,1,{f,29}}. % '-choose1/2-lc$^1/1-1-'/1


{function, open, 2, 8}.
  {label,7}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2522-b/next-probe/loop_exits.erl",
                     6}]}.
    {func_info,{atom,loop_exits},{atom,open},2}.
  {label,8}.
    {call_only,2,{f,10}}. % choose/2


{function, choose, 2, 10}.
  {label,9}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2522-b/next-probe/loop_exits.erl",
                     7}]}.
    {func_info,{atom,loop_exits},{atom,choose},2}.
  {label,10}.
    {select_val,{x,0},{f,9},{list,[{atom,false},{f,12},{atom,true},{f,11}]}}.
  {label,11}.
    {move,{x,1},{x,0}}.
    {call_only,1,{f,18}}. % '-choose/2-lc$^0/1-0-'/1
  {label,12}.
    {move,{x,1},{x,0}}.
    {call_only,1,{f,22}}. % '-choose/2-lc$^1/1-1-'/1


{function, module_info, 0, 14}.
  {label,13}.
    {line,[]}.
    {func_info,{atom,loop_exits},{atom,module_info},0}.
  {label,14}.
    {move,{atom,loop_exits},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 16}.
  {label,15}.
    {line,[]}.
    {func_info,{atom,loop_exits},{atom,module_info},1}.
  {label,16}.
    {move,{x,0},{x,1}}.
    {move,{atom,loop_exits},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-choose/2-lc$^0/1-0-', 1, 18}.
  {label,17}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2522-b/next-probe/loop_exits.erl",
                     7}]}.
    {func_info,{atom,loop_exits},{atom,'-choose/2-lc$^0/1-0-'},1}.
  {label,18}.
    {test,is_nonempty_list,{f,19},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {gc_bif,abs,{f,0},2,[{x,1}],{x,1}}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {call,1,{f,18}}. % '-choose/2-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,{t_list,{t_number,{0,'+inf'}},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,19}.
    {test,is_nil,{f,20},[{x,0}]}.
    return.
  {label,20}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-choose/2-lc$^1/1-1-', 1, 22}.
  {label,21}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2522-b/next-probe/loop_exits.erl",
                     8}]}.
    {func_info,{atom,loop_exits},{atom,'-choose/2-lc$^1/1-1-'},1}.
  {label,22}.
    {test,is_nonempty_list,{f,23},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {gc_bif,round,{f,0},2,[{x,1}],{x,1}}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {call,1,{f,22}}. % '-choose/2-lc$^1/1-1-'/1
    {'%',{var_info,{x,0},[{type,{t_list,{t_integer,any},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,23}.
    {test,is_nil,{f,24},[{x,0}]}.
    return.
  {label,24}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{atom,bad_generator},{x,0}]}}.
    {call_ext_only,1,{extfunc,erlang,error,1}}.


{function, '-choose1/2-lc$^0/1-0-', 1, 26}.
  {label,25}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2522-b/next-probe/loop_exits.erl",
                     4}]}.
    {func_info,{atom,loop_exits},{atom,'-choose1/2-lc$^0/1-0-'},1}.
  {label,26}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,27},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {gc_bif,abs,{f,0},2,[{x,1}],{x,1}}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {call,1,{f,26}}. % '-choose1/2-lc$^0/1-0-'/1
    {'%',{var_info,{x,0},[{type,{t_list,{t_number,{0,'+inf'}},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,27}.
    return.


{function, '-choose1/2-lc$^1/1-1-', 1, 29}.
  {label,28}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2522-b/next-probe/loop_exits.erl",
                     5}]}.
    {func_info,{atom,loop_exits},{atom,'-choose1/2-lc$^1/1-1-'},1}.
  {label,29}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,30},[{x,0}]}.
    {get_list,{x,0},{x,1},{x,0}}.
    {gc_bif,round,{f,0},2,[{x,1}],{x,1}}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {call,1,{f,29}}. % '-choose1/2-lc$^1/1-1-'/1
    {'%',{var_info,{x,0},[{type,{t_list,{t_integer,any},nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,30}.
    return.
