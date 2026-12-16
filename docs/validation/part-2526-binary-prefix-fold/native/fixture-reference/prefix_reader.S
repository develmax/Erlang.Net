{module, prefix_reader}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{open,2},{run,1}]}.

{attributes, []}.

{labels, 31}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2526-c/next-probe/prefix_reader.erl",
                     3}]}.
    {func_info,{atom,prefix_reader},{atom,run},1}.
  {label,2}.
    {move,nil,{x,1}}.
    {call_only,2,{f,4}}. % scan/2


{function, scan, 2, 4}.
  {label,3}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2526-c/next-probe/prefix_reader.erl",
                     4}]}.
    {func_info,{atom,prefix_reader},{atom,scan},2}.
  {label,4}.
    {'%',{var_info,{x,1},[{type,{t_list,{t_integer,{0,255}},nil}}]}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2526-c/next-probe/prefix_reader.erl",
                     5}]}.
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
          {f,9},
          [{x,3},
           {tr,{x,2},{t_integer,{0,7}}},
           1,
           {field_flags,[{anno,[7,
                                {file,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2526-c/next-probe/prefix_reader.erl"}]},
                         unsigned,big]}]}.
    {bs_match,{f,9},
              {x,3},
              {commands,[{ensure_at_least,1,1},
                         {integer,4,{literal,[]},1,1,{x,2}}]}}.
    {test,is_eq_exact,{f,5},[{x,2},{integer,0}]}.
    {bs_match,{f,9},
              {x,3},
              {commands,[{ensure_at_least,7,1},
                         {integer,4,{literal,[]},7,1,{x,0}},
                         {get_tail,4,1,{x,2}}]}}.
    {move,{x,0},{y,1}}.
    {move,{x,2},{x,0}}.
    {jump,{f,7}}.
  {label,5}.
    {bs_match,{f,9},
              {x,3},
              {commands,[{ensure_at_least,1,1},
                         {integer,4,{literal,[]},1,1,{x,2}}]}}.
    {test,is_eq_exact,{f,6},[{x,2},{integer,0}]}.
    {bs_match,{f,9},
              {x,3},
              {commands,[{ensure_at_least,14,1},
                         {integer,4,{literal,[]},14,1,{x,0}},
                         {get_tail,4,1,{x,2}}]}}.
    {move,{x,0},{y,1}}.
    {move,{x,2},{x,0}}.
    {jump,{f,7}}.
  {label,6}.
    {bs_match,{f,9},
              {x,3},
              {commands,[{ensure_at_least,6,1},
                         {integer,4,{literal,[]},6,1,{x,0}},
                         {get_tail,4,1,{x,2}}]}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2526-c/next-probe/prefix_reader.erl",
                     10}]}.
    {gc_bif,'*',{f,0},3,[{tr,{x,0},{t_integer,{0,63}}},{integer,16384}],{x,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,2},{x,0}}.
  {label,7}.
    {move,{x,1},{x,2}}.
    {move,{x,0},{x,1}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2526-c/next-probe/prefix_reader.erl",
                     13}]}.
    {call,3,{f,11}}. % take/3
    {'%',{var_info,{x,0},
                   [{type,{t_tuple,2,true,
                                   #{1 => {t_list,{t_integer,{0,255}},nil},
                                     2 => {t_bitstring,1,false}}}}]}}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{y,0}}.
    {test,is_ge,{f,8},[{tr,{y,1},{t_integer,{0,'+inf'}}},{integer,16384}]}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,4},2}. % scan/2
  {label,8}.
    {move,{y,0},{y,1}}.
    {trim,1,1}.
    {move,{x,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2526-c/next-probe/prefix_reader.erl",
                     15}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{x,0},{y,0}]}}.
    {deallocate,1}.
    return.
  {label,9}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2526-c/next-probe/prefix_reader.erl",
                     6}]}.
    {case_end,{x,0}}.


{function, take, 3, 11}.
  {label,10}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2526-c/next-probe/prefix_reader.erl",
                     17}]}.
    {func_info,{atom,prefix_reader},{atom,take},3}.
  {label,11}.
    {'%',{var_info,{x,0},[{type,{t_integer,any}}]}}.
    {'%',{var_info,{x,1},[{type,{t_bitstring,1,false}}]}}.
    {'%',{var_info,{x,2},[{type,{t_list,{t_integer,{0,255}},nil}}]}}.
    {test,is_eq_exact,{f,12},[{tr,{x,0},{t_integer,any}},{integer,0}]}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{x,2},{x,1}]}}.
    return.
  {label,12}.
    {allocate,2,3}.
    {move,{x,2},{y,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2526-c/next-probe/prefix_reader.erl",
                     18}]}.
    {call,1,{f,14}}. % one/1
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
    {call_last,3,{f,11},2}. % take/3


{function, one, 1, 14}.
  {label,13}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2526-c/next-probe/prefix_reader.erl",
                     19}]}.
    {func_info,{atom,prefix_reader},{atom,one},1}.
  {label,14}.
    {'%',{var_info,{x,0},
                   [{type,{t_bitstring,1,false}},accepts_match_context]}}.
    {bs_start_match4,{atom,no_fail},1,{x,0},{x,0}}.
    {bs_get_position,{x,0},{x,1},1}.
    {bs_match,{f,15},
              {x,0},
              {commands,[{ensure_at_least,8,1},
                         {integer,1,{literal,[]},8,1,{x,1}},
                         {get_tail,2,1,{x,0}}]}}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,1},{x,0}]}}.
    return.
  {label,15}.
    {bs_set_position,{x,0},{x,1}}.
    {bs_get_tail,{x,0},{x,0},1}.
    {jump,{f,13}}.


{function, open, 2, 17}.
  {label,16}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2526-c/next-probe/prefix_reader.erl",
                     20}]}.
    {func_info,{atom,prefix_reader},{atom,open},2}.
  {label,17}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2526-c/next-probe/prefix_reader.erl",
                     21}]}.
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
          {f,23},
          [{x,3},
           {tr,{x,2},{t_integer,{0,7}}},
           1,
           {field_flags,[{anno,[23,
                                {file,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2526-c/next-probe/prefix_reader.erl"}]},
                         unsigned,big]}]}.
    {bs_match,{f,23},
              {x,3},
              {commands,[{ensure_at_least,1,1},
                         {integer,4,{literal,[]},1,1,{x,2}}]}}.
    {test,is_eq_exact,{f,18},[{x,2},{integer,0}]}.
    {bs_match,{f,23},
              {x,3},
              {commands,[{ensure_at_least,7,1},
                         {integer,4,{literal,[]},7,1,{x,0}},
                         {get_tail,4,1,{x,2}}]}}.
    {move,{x,0},{y,1}}.
    {move,{x,2},{x,0}}.
    {jump,{f,20}}.
  {label,18}.
    {bs_match,{f,23},
              {x,3},
              {commands,[{ensure_at_least,1,1},
                         {integer,4,{literal,[]},1,1,{x,2}}]}}.
    {test,is_eq_exact,{f,19},[{x,2},{integer,0}]}.
    {bs_match,{f,23},
              {x,3},
              {commands,[{ensure_at_least,14,1},
                         {integer,4,{literal,[]},14,1,{x,0}},
                         {get_tail,4,1,{x,2}}]}}.
    {move,{x,0},{y,1}}.
    {move,{x,2},{x,0}}.
    {jump,{f,20}}.
  {label,19}.
    {bs_match,{f,23},
              {x,3},
              {commands,[{ensure_at_least,6,1},
                         {integer,4,{literal,[]},6,1,{x,0}},
                         {get_tail,4,1,{x,2}}]}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2526-c/next-probe/prefix_reader.erl",
                     25}]}.
    {gc_bif,'*',{f,0},3,[{tr,{x,0},{t_integer,{0,63}}},{integer,1024}],{x,0}}.
    {move,{x,0},{y,1}}.
    {move,{x,2},{x,0}}.
  {label,20}.
    {move,{x,1},{x,2}}.
    {move,{x,0},{x,1}}.
    {move,{y,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2526-c/next-probe/prefix_reader.erl",
                     27}]}.
    {call,3,{f,25}}. % unsafe/3
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,
                     {t_atom,[absent]},
                     none,none,
                     {t_tuple,2,true,#{2 => {t_bitstring,1,false}}},
                     none,none}}]}}.
    {test,is_tuple,
          {f,22},
          [{tr,{x,0},
               {t_union,{t_atom,[absent]},
                        none,none,
                        {t_tuple,2,true,#{2 => {t_bitstring,1,false}}},
                        none,none}}]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{y,0}}.
    {test,is_ge,{f,21},[{tr,{y,1},{t_integer,{0,'+inf'}}},{integer,1024}]}.
    {move,{y,0},{x,0}}.
    {call_last,2,{f,17},2}. % open/2
  {label,21}.
    {move,{y,0},{y,1}}.
    {trim,1,1}.
    {move,{x,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2526-c/next-probe/prefix_reader.erl",
                     29}]}.
    {call_ext,1,{extfunc,lists,reverse,1}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{x,0},{y,0}]}}.
    {deallocate,1}.
    return.
  {label,22}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2526-c/next-probe/prefix_reader.erl",
                     27}]}.
    {badmatch,{atom,absent}}.
  {label,23}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2526-c/next-probe/prefix_reader.erl",
                     22}]}.
    {case_end,{x,0}}.


{function, unsafe, 3, 25}.
  {label,24}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2526-c/next-probe/prefix_reader.erl",
                     31}]}.
    {func_info,{atom,prefix_reader},{atom,unsafe},3}.
  {label,25}.
    {'%',{var_info,{x,0},[{type,{t_integer,{0,'+inf'}}}]}}.
    {'%',{var_info,{x,1},[{type,{t_bitstring,1,false}}]}}.
    {test,is_eq_exact,{f,26},[{tr,{x,0},{t_integer,{0,'+inf'}}},{integer,1}]}.
    {move,{atom,absent},{x,0}}.
    return.
  {label,26}.
    {test_heap,3,3}.
    {put_tuple2,{x,0},{list,[{x,2},{x,1}]}}.
    return.


{function, module_info, 0, 28}.
  {label,27}.
    {line,[]}.
    {func_info,{atom,prefix_reader},{atom,module_info},0}.
  {label,28}.
    {move,{atom,prefix_reader},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 30}.
  {label,29}.
    {line,[]}.
    {func_info,{atom,prefix_reader},{atom,module_info},1}.
  {label,30}.
    {move,{x,0},{x,1}}.
    {move,{atom,prefix_reader},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
