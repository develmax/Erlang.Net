{module, cursor_input}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{open,1},{run,1}]}.

{attributes, []}.

{labels, 32}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2527/next-probe/cursor_input.erl",
                     3}]}.
    {func_info,{atom,cursor_input},{atom,run},1}.
  {label,2}.
    {'%',{var_info,{x,0},[accepts_match_context]}}.
    {test,bs_start_match3,{f,1},1,[{x,0}],{x,1}}.
    {bs_get_position,{x,1},{x,0},2}.
    {bs_match,{f,3},
              {x,1},
              {commands,[{ensure_at_least,1,1},
                         {skip,1},
                         {get_tail,2,1,{x,0}}]}}.
    {call_only,1,{f,5}}. % relay/1
  {label,3}.
    {bs_set_position,{x,1},{x,0}}.
    {bs_get_tail,{x,1},{x,0},2}.
    {jump,{f,1}}.


{function, relay, 1, 5}.
  {label,4}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2527/next-probe/cursor_input.erl",
                     4}]}.
    {func_info,{atom,cursor_input},{atom,relay},1}.
  {label,5}.
    {'%',{var_info,{x,0},[{type,{t_bitstring,1,false}}]}}.
    {move,nil,{x,1}}.
    {call_only,2,{f,9}}. % scan/2


{function, open, 1, 7}.
  {label,6}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2527/next-probe/cursor_input.erl",
                     5}]}.
    {func_info,{atom,cursor_input},{atom,open},1}.
  {label,7}.
    {move,nil,{x,1}}.
    {call_only,2,{f,22}}. % plain/2


{function, scan, 2, 9}.
  {label,8}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2527/next-probe/cursor_input.erl",
                     6}]}.
    {func_info,{atom,cursor_input},{atom,scan},2}.
  {label,9}.
    {'%',{var_info,{x,0},[{type,{t_bitstring,1,false}}]}}.
    {'%',{var_info,{x,1},[{type,{t_list,{t_integer,{0,255}},nil}}]}}.
    {allocate,2,2}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2527/next-probe/cursor_input.erl",
                     7}]}.
    {gc_bif,bit_size,{f,0},2,[{tr,{x,0},{t_bitstring,1,false}}],{x,2}}.
    {gc_bif,'band',
            {f,0},
            3,
            [{tr,{x,2},{t_integer,{0,288230376151711743}}},{integer,7}],
            {x,2}}.
    {bs_start_match4,{atom,no_fail},3,{x,0},{x,3}}.
    {test,bs_skip_bits2,
          {f,14},
          [{x,3},
           {tr,{x,2},{t_integer,{0,7}}},
           1,
           {field_flags,[{anno,[9,
                                {file,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2527/next-probe/cursor_input.erl"}]},
                         unsigned,big]}]}.
    {bs_match,{f,14},
              {x,3},
              {commands,[{ensure_at_least,1,1},
                         {integer,4,{literal,[]},1,1,{x,2}}]}}.
    {test,is_eq_exact,{f,10},[{x,2},{integer,0}]}.
    {bs_match,{f,14},
              {x,3},
              {commands,[{ensure_at_least,7,1},
                         {integer,4,{literal,[]},7,1,{x,0}},
                         {get_tail,4,1,{x,2}}]}}.
    {move,{x,0},{y,1}}.
    {move,{x,2},{x,0}}.
    {jump,{f,12}}.
  {label,10}.
    {bs_match,{f,14},
              {x,3},
              {commands,[{ensure_at_least,1,1},
                         {integer,4,{literal,[]},1,1,{x,2}}]}}.
    {test,is_eq_exact,{f,11},[{x,2},{integer,0}]}.
    {bs_match,{f,14},
              {x,3},
              {commands,[{ensure_at_least,14,1},
                         {integer,4,{literal,[]},14,1,{x,0}},
                         {get_tail,4,1,{x,2}}]}}.
    {move,{x,0},{y,1}}.
    {move,{x,2},{x,0}}.
    {jump,{f,12}}.
  {label,11}.
    {bs_match,{f,14},
              {x,3},
              {commands,[{ensure_at_least,6,1},
                         {integer,4,{literal,[]},6,1,{x,0}},
                         {get_tail,4,1,{x,2}}]}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2527/next-probe/cursor_input.erl",
                     12}]}.
    {gc_bif,'*',{f,0},3,[{tr,{x,0},{t_integer,{0,63}}},{integer,16384}],{x,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,2},{x,0}}.
  {label,12}.
    {move,{x,1},{x,2}}.
    {move,{x,0},{x,1}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2527/next-probe/cursor_input.erl",
                     15}]}.
    {call,3,{f,16}}. % take/3
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_list,{t_integer,{0,255}},nil},
                                     2 => {t_bitstring,1,false}}}}]}}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{y,0}}.
    {test,is_ge,{f,13},[{tr,{y,1},{t_integer,{0,'+inf'}}},{integer,16384}]}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,9},2}. % scan/2
  {label,13}.
    {move,{y,0},{y,1}}.
    {trim,1,1}.
    {move,{x,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2527/next-probe/cursor_input.erl",
                     17}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{x,0},{y,0}]}}.
    {deallocate,1}.
    return.
  {label,14}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2527/next-probe/cursor_input.erl",
                     8}]}.
    {case_end,{x,0}}.


{function, take, 3, 16}.
  {label,15}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2527/next-probe/cursor_input.erl",
                     19}]}.
    {func_info,{atom,cursor_input},{atom,take},3}.
  {label,16}.
    {'%',{var_info,{x,0},[{type,{t_integer,any}}]}}.
    {'%',{var_info,{x,1},[{type,{t_bitstring,1,false}}]}}.
    {'%',{var_info,{x,2},[{type,{t_list,{t_integer,{0,255}},nil}}]}}.
    {test,is_eq_exact,{f,17},[{tr,{x,0},{t_integer,any}},{integer,0}]}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{x,2},{x,1}]}}.
    return.
  {label,17}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2527/next-probe/cursor_input.erl",
                     20}]}.
    {call,1,{f,19}}. % one/1
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_integer,{0,255}},
                                     2 => {t_bitstring,1,false}}}}]}}.
    {gc_bif,'-',{f,0},1,[{tr,{y,1},{t_integer,any}},{integer,1}],{x,1}}.
    {test_heap,2,2}.
    {get_tuple_element,{x,0},0,{x,2}}.
    {put_list,{x,2},{y,0},{x,2}}.
    {get_tuple_element,{x,0},1,{x,0}}.
    {swap,{x,0},{x,1}}.
    {call_last,3,{f,16},2}. % take/3


{function, one, 1, 19}.
  {label,18}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2527/next-probe/cursor_input.erl",
                     21}]}.
    {func_info,{atom,cursor_input},{atom,one},1}.
  {label,19}.
    {'%',{var_info,{x,0},
                   [{type,{t_bitstring,1,false}},accepts_match_context]}}.
    {bs_start_match4,{atom,no_fail},1,{x,0},{x,0}}.
    {bs_get_position,{x,0},{x,1},1}.
    {bs_match,{f,20},
              {x,0},
              {commands,[{ensure_at_least,8,1},
                         {integer,1,{literal,[]},8,1,{x,1}},
                         {get_tail,2,1,{x,0}}]}}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,1},{x,0}]}}.
    return.
  {label,20}.
    {bs_set_position,{x,0},{x,1}}.
    {bs_get_tail,{x,0},{x,0},1}.
    {jump,{f,18}}.


{function, plain, 2, 22}.
  {label,21}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2527/next-probe/cursor_input.erl",
                     22}]}.
    {func_info,{atom,cursor_input},{atom,plain},2}.
  {label,22}.
    {'%',{var_info,{x,1},[{type,{t_list,{t_integer,{0,255}},nil}}]}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2527/next-probe/cursor_input.erl",
                     23}]}.
    {gc_bif,bit_size,{f,0},2,[{x,0}],{x,2}}.
    {allocate,2,3}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {gc_bif,'band',
            {f,0},
            3,
            [{tr,{x,2},{t_integer,{0,288230376151711743}}},{integer,7}],
            {x,2}}.
    {bs_start_match4,{atom,no_fail},3,{x,0},{x,3}}.
    {test,bs_skip_bits2,
          {f,27},
          [{x,3},
           {tr,{x,2},{t_integer,{0,7}}},
           1,
           {field_flags,[{anno,[25,
                                {file,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2527/next-probe/cursor_input.erl"}]},
                         unsigned,big]}]}.
    {bs_match,{f,27},
              {x,3},
              {commands,[{ensure_at_least,1,1},
                         {integer,4,{literal,[]},1,1,{x,2}}]}}.
    {test,is_eq_exact,{f,23},[{x,2},{integer,0}]}.
    {bs_match,{f,27},
              {x,3},
              {commands,[{ensure_at_least,7,1},
                         {integer,4,{literal,[]},7,1,{x,0}},
                         {get_tail,4,1,{x,2}}]}}.
    {move,{x,0},{y,1}}.
    {move,{x,2},{x,0}}.
    {jump,{f,25}}.
  {label,23}.
    {bs_match,{f,27},
              {x,3},
              {commands,[{ensure_at_least,1,1},
                         {integer,4,{literal,[]},1,1,{x,2}}]}}.
    {test,is_eq_exact,{f,24},[{x,2},{integer,0}]}.
    {bs_match,{f,27},
              {x,3},
              {commands,[{ensure_at_least,14,1},
                         {integer,4,{literal,[]},14,1,{x,0}},
                         {get_tail,4,1,{x,2}}]}}.
    {move,{x,0},{y,1}}.
    {move,{x,2},{x,0}}.
    {jump,{f,25}}.
  {label,24}.
    {bs_match,{f,27},
              {x,3},
              {commands,[{ensure_at_least,6,1},
                         {integer,4,{literal,[]},6,1,{x,0}},
                         {get_tail,4,1,{x,2}}]}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2527/next-probe/cursor_input.erl",
                     28}]}.
    {gc_bif,'*',{f,0},3,[{tr,{x,0},{t_integer,{0,63}}},{integer,16384}],{x,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,2},{x,0}}.
  {label,25}.
    {move,{x,1},{x,2}}.
    {move,{x,0},{x,1}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2527/next-probe/cursor_input.erl",
                     31}]}.
    {call,3,{f,16}}. % take/3
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_list,{t_integer,{0,255}},nil},
                                     2 => {t_bitstring,1,false}}}}]}}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{y,0}}.
    {test,is_ge,{f,26},[{tr,{y,1},{t_integer,{0,'+inf'}}},{integer,16384}]}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,22},2}. % plain/2
  {label,26}.
    {move,{y,0},{y,1}}.
    {trim,1,1}.
    {move,{x,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2527/next-probe/cursor_input.erl",
                     33}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{x,0},{y,0}]}}.
    {deallocate,1}.
    return.
  {label,27}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2527/next-probe/cursor_input.erl",
                     24}]}.
    {case_end,{x,0}}.


{function, module_info, 0, 29}.
  {label,28}.
    {line,[]}.
    {func_info,{atom,cursor_input},{atom,module_info},0}.
  {label,29}.
    {move,{atom,cursor_input},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 31}.
  {label,30}.
    {line,[]}.
    {func_info,{atom,cursor_input},{atom,module_info},1}.
  {label,31}.
    {move,{x,0},{x,1}}.
    {move,{atom,cursor_input},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
