{module, byte_arms}.  %% version = 0

{exports, [{many,1},{module_info,0},{module_info,1},{run,1}]}.

{attributes, []}.

{labels, 19}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2517/next-probe/byte_arms.erl",
                     3}]}.
    {func_info,{atom,byte_arms},{atom,run},1}.
  {label,2}.
    {allocate,0,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2517/next-probe/byte_arms.erl",
                     4}]}.
    {call_ext,1,{extfunc,erlang,list_to_binary,1}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2517/next-probe/byte_arms.erl",
                     5}]}.
    {gc_bif,byte_size,{f,0},1,[{tr,{x,0},{t_bitstring,8,false}}],{x,1}}.
    {test,is_ge,
          {f,3},
          [{integer,2},{tr,{x,1},{t_integer,{0,288230376151711743}}}]}.
    {test_heap,4,2}.
    {put_list,{x,1},{x,0},{x,0}}.
    {put_list,{atom,tiny},{x,0},{x,0}}.
    {deallocate,0}.
    return.
  {label,3}.
    {test,is_ge,
          {f,4},
          [{integer,15},{tr,{x,1},{t_integer,{3,288230376151711743}}}]}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2517/next-probe/byte_arms.erl",
                     7}]}.
    {bs_create_bin,{f,0},
                   4,2,8,
                   {x,1},
                   {list,[{atom,integer},
                          0,1,nil,
                          {integer,5},
                          {integer,4},
                          {atom,integer},
                          2,1,nil,
                          {tr,{x,1},{t_integer,{3,15}}},
                          {integer,4}]}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {put_list,{atom,larger},{x,0},{x,0}}.
    {deallocate,0}.
    return.
  {label,4}.
    {move,{integer,7},{x,1}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2517/next-probe/byte_arms.erl",
                     8}]}.
    {call,2,{f,8}}. % send/2
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_bitstring,8,false},
                                     2 => {t_integer,{7,7}}}}}]}}.
    {test_heap,2,1}.
    {put_list,{atom,big},{x,0},{x,0}}.
    {deallocate,0}.
    return.


{function, many, 1, 6}.
  {label,5}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2517/next-probe/byte_arms.erl",
                     10}]}.
    {func_info,{atom,byte_arms},{atom,many},1}.
  {label,6}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2517/next-probe/byte_arms.erl",
                     11}]}.
    {gc_bif,length,{f,0},1,[{x,0}],{x,1}}.
    {allocate,1,2}.
    {move,{x,1},{y,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2517/next-probe/byte_arms.erl",
                     19}]}.
    {call,1,{f,14}}. % '-many/1-lc$^0/1-0-'/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_list,
                     {t_cons,
                         {t_union,
                             {t_atom,[big,larger,sep,tiny]},
                             none,
                             {t_integer,{0,2}},
                             none,none,
                             {t_bitstring,8,false}},
                         {t_union,none,none,none,
                             {t_tuple,2,true,
                                 #{1 => {t_bitstring,8,false},
                                   2 => {t_integer,{7,7}}}},
                             none,
                             {t_bitstring,8,false}}},
                     nil}}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{y,0},{x,0}]}}.
    {deallocate,1}.
    return.


{function, send, 2, 8}.
  {label,7}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2517/next-probe/byte_arms.erl",
                     20}]}.
    {func_info,{atom,byte_arms},{atom,send},2}.
  {label,8}.
    {'%',{var_info,{x,0},[{type,{t_bitstring,8,false}}]}}.
    {'%',{var_info,{x,1},[{type,{t_integer,{7,7}}}]}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{x,0},{integer,7}]}}.
    return.


{function, module_info, 0, 10}.
  {label,9}.
    {line,[]}.
    {func_info,{atom,byte_arms},{atom,module_info},0}.
  {label,10}.
    {move,{atom,byte_arms},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 12}.
  {label,11}.
    {line,[]}.
    {func_info,{atom,byte_arms},{atom,module_info},1}.
  {label,12}.
    {move,{x,0},{x,1}}.
    {move,{atom,byte_arms},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.


{function, '-many/1-lc$^0/1-0-', 1, 14}.
  {label,13}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2517/next-probe/byte_arms.erl",
                     19}]}.
    {func_info,{atom,byte_arms},{atom,'-many/1-lc$^0/1-0-'},1}.
  {label,14}.
    {'%',{var_info,{x,0},[{type,{t_list,any,nil}}]}}.
    {test,is_nonempty_list,{f,18},[{x,0}]}.
    {allocate,2,1}.
    {init_yregs,{list,[{y,0}]}}.
    {get_list,{x,0},{x,0},{y,1}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2517/next-probe/byte_arms.erl",
                     13}]}.
    {call_ext,1,{extfunc,erlang,iolist_to_binary,1}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2517/next-probe/byte_arms.erl",
                     14}]}.
    {gc_bif,byte_size,{f,0},1,[{tr,{x,0},{t_bitstring,8,false}}],{x,1}}.
    {test,is_ge,
          {f,15},
          [{integer,2},{tr,{x,1},{t_integer,{0,288230376151711743}}}]}.
    {test_heap,6,2}.
    {put_list,{atom,sep},{x,0},{x,0}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {put_list,{atom,tiny},{x,0},{x,0}}.
    {move,{x,0},{y,0}}.
    {jump,{f,17}}.
  {label,15}.
    {test,is_ge,
          {f,16},
          [{integer,15},{tr,{x,1},{t_integer,{3,288230376151711743}}}]}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2517/next-probe/byte_arms.erl",
                     16}]}.
    {bs_create_bin,{f,0},
                   6,2,8,
                   {x,1},
                   {list,[{atom,integer},
                          0,1,nil,
                          {integer,5},
                          {integer,4},
                          {atom,integer},
                          2,1,nil,
                          {tr,{x,1},{t_integer,{3,15}}},
                          {integer,4}]}}.
    {put_list,{atom,sep},{x,0},{x,0}}.
    {put_list,{x,1},{x,0},{x,0}}.
    {put_list,{atom,larger},{x,0},{x,0}}.
    {move,{x,0},{y,0}}.
    {jump,{f,17}}.
  {label,16}.
    {move,{integer,7},{x,1}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2517/next-probe/byte_arms.erl",
                     17}]}.
    {call,2,{f,8}}. % send/2
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_bitstring,8,false},
                                     2 => {t_integer,{7,7}}}}}]}}.
    {test_heap,2,1}.
    {put_list,{atom,big},{x,0},{x,0}}.
    {move,{x,0},{y,0}}.
  {label,17}.
    {move,{y,1},{x,0}}.
    {move,{y,0},{y,1}}.
    {trim,1,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2517/next-probe/byte_arms.erl",
                     19}]}.
    {call,1,{f,14}}. % '-many/1-lc$^0/1-0-'/1
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_list,
                     {t_cons,
                         {t_union,
                             {t_atom,[big,larger,sep,tiny]},
                             none,
                             {t_integer,{0,2}},
                             none,none,
                             {t_bitstring,8,false}},
                         {t_union,none,none,none,
                             {t_tuple,2,true,
                                 #{1 => {t_bitstring,8,false},
                                   2 => {t_integer,{7,7}}}},
                             none,
                             {t_bitstring,8,false}}},
                     nil}}]}}.
    {test_heap,2,1}.
    {put_list,{y,0},{x,0},{x,0}}.
    {deallocate,1}.
    return.
  {label,18}.
    return.
