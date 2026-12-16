{module, binary_fields}.  %% version = 0

{exports, [{again,1},
           {module_info,0},
           {module_info,1},
           {plain,1},
           {run,1},
           {sized,1},
           {word,1}]}.

{attributes, []}.

{labels, 23}.


{function, run, 1, 2}.
  {label,1}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl",
                     3}]}.
    {func_info,{atom,binary_fields},{atom,run},1}.
  {label,2}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl",
                     5}]}.
    {gc_bif,bit_size,{f,0},1,[{x,0}],{x,1}}.
    {gc_bif,'band',
            {f,0},
            2,
            [{tr,{x,1},{t_integer,{0,288230376151711743}}},{integer,7}],
            {x,1}}.
    {bs_start_match4,{atom,no_fail},2,{x,0},{x,2}}.
    {test,bs_skip_bits2,
          {f,3},
          [{x,2},
           {tr,{x,1},{t_integer,{0,7}}},
           1,
           {field_flags,[{anno,[6,
                                {file,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl"}]},
                         unsigned,big]}]}.
    {bs_match,{f,3},
              {x,2},
              {commands,[{ensure_at_least,24,1},
                         {binary,3,{literal,[]},3,8,{x,0}}]}}.
    {allocate,1,3}.
    {init_yregs,{list,[{y,0}]}}.
    {bs_get_tail,{x,2},{y,0},3}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl",
                     7}]}.
    {call_ext,1,{extfunc,erlang,binary_to_list,1}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{x,0},{y,0}]}}.
    {deallocate,1}.
    return.
  {label,3}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl",
                     6}]}.
    {badmatch,{x,0}}.


{function, word, 1, 5}.
  {label,4}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl",
                     10}]}.
    {func_info,{atom,binary_fields},{atom,word},1}.
  {label,5}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl",
                     11}]}.
    {gc_bif,bit_size,{f,0},1,[{x,0}],{x,1}}.
    {gc_bif,'band',
            {f,0},
            2,
            [{tr,{x,1},{t_integer,{0,288230376151711743}}},{integer,7}],
            {x,1}}.
    {bs_start_match4,{atom,no_fail},2,{x,0},{x,2}}.
    {test,bs_skip_bits2,
          {f,6},
          [{x,2},
           {tr,{x,1},{t_integer,{0,7}}},
           1,
           {field_flags,[{anno,[12,
                                {file,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl"}]},
                         unsigned,big]}]}.
    {bs_match,{f,6},
              {x,2},
              {commands,[{ensure_at_least,16,1},
                         {integer,3,{literal,[]},2,8,{x,0}},
                         {get_tail,3,1,{x,1}}]}}.
    {test_heap,3,2}.
    {put_tuple2,{x,0},{list,[{x,0},{x,1}]}}.
    return.
  {label,6}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl",
                     12}]}.
    {badmatch,{x,0}}.


{function, plain, 1, 8}.
  {label,7}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl",
                     14}]}.
    {func_info,{atom,binary_fields},{atom,plain},1}.
  {label,8}.
    {'%',{var_info,{x,0},[accepts_match_context]}}.
    {test,bs_start_match3,{f,10},1,[{x,0}],{x,1}}.
    {bs_get_position,{x,1},{x,0},2}.
    {bs_match,{f,9},
              {x,1},
              {commands,[{ensure_at_least,16,1},
                         {binary,2,{literal,[]},2,8,{x,0}}]}}.
    {allocate,1,2}.
    {init_yregs,{list,[{y,0}]}}.
    {bs_get_tail,{x,1},{y,0},2}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl",
                     16}]}.
    {call_ext,1,{extfunc,erlang,binary_to_list,1}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{x,0},{y,0}]}}.
    {deallocate,1}.
    return.
  {label,9}.
    {bs_set_position,{x,1},{x,0}}.
    {bs_get_tail,{x,1},{x,0},2}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl",
                     15}]}.
    {badmatch,{x,0}}.
  {label,10}.
    {badmatch,{x,0}}.


{function, sized, 1, 12}.
  {label,11}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl",
                     18}]}.
    {func_info,{atom,binary_fields},{atom,sized},1}.
  {label,12}.
    {'%',{var_info,{x,0},[accepts_match_context]}}.
    {test,bs_start_match3,{f,15},1,[{x,0}],{x,1}}.
    {bs_get_position,{x,1},{x,0},2}.
    {bs_match,{f,14},
              {x,1},
              {commands,[{ensure_at_least,3,1},
                         {integer,2,{literal,[]},3,1,{x,0}}]}}.
    {bs_get_position,{x,1},{x,2},2}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl",
                     20}]}.
    {gc_bif,'+',{f,0},3,[{tr,{x,0},{t_integer,{0,7}}},{integer,2}],{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl",
                     21}]}.
    {gc_bif,bit_size,{f,0},3,[{tr,{x,1},{t_bs_context,1}}],{x,3}}.
    {gc_bif,'band',
            {f,0},
            4,
            [{tr,{x,3},{t_integer,{0,288230376151711743}}},{integer,7}],
            {x,3}}.
    {test,bs_skip_bits2,
          {f,13},
          [{x,1},
           {tr,{x,3},{t_integer,{0,7}}},
           1,
           {field_flags,[{anno,[22,
                                {file,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl"}]},
                         unsigned,big]}]}.
    {test,bs_get_binary2,
          {f,13},
          3,
          [{tr,{x,1},{t_bs_context,1}},
           {tr,{x,0},{t_integer,{2,9}}},
           8,
           {field_flags,[{anno,[22,
                                {file,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl"}]},
                         unsigned,big]}],
          {x,0}}.
    {allocate,1,2}.
    {init_yregs,{list,[{y,0}]}}.
    {bs_get_tail,{x,1},{y,0},2}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl",
                     23}]}.
    {call_ext,1,{extfunc,erlang,binary_to_list,1}}.
    {test_heap,3,1}.
    {put_tuple2,{x,0},{list,[{x,0},{y,0}]}}.
    {deallocate,1}.
    return.
  {label,13}.
    {bs_set_position,{x,1},{x,2}}.
    {bs_get_tail,{x,1},{x,0},2}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl",
                     22}]}.
    {badmatch,{x,0}}.
  {label,14}.
    {bs_set_position,{x,1},{x,0}}.
    {bs_get_tail,{x,1},{x,0},2}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl",
                     19}]}.
    {badmatch,{x,0}}.
  {label,15}.
    {badmatch,{x,0}}.


{function, again, 1, 17}.
  {label,16}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl",
                     25}]}.
    {func_info,{atom,binary_fields},{atom,again},1}.
  {label,17}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl",
                     26}]}.
    {gc_bif,bit_size,{f,0},1,[{x,0}],{x,1}}.
    {gc_bif,'band',
            {f,0},
            2,
            [{tr,{x,1},{t_integer,{0,288230376151711743}}},{integer,7}],
            {x,1}}.
    {bs_start_match4,{atom,no_fail},2,{x,0},{x,2}}.
    {test,bs_skip_bits2,
          {f,18},
          [{x,2},
           {tr,{x,1},{t_integer,{0,7}}},
           1,
           {field_flags,[{anno,[27,
                                {file,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl"}]},
                         unsigned,big]}]}.
    {bs_match,{f,18},
              {x,2},
              {commands,[{ensure_at_least,16,1},
                         {binary,3,{literal,[]},2,8,{x,1}}]}}.
    {allocate,2,3}.
    {init_yregs,{list,[{y,0}]}}.
    {move,{x,0},{y,1}}.
    {bs_get_tail,{x,2},{y,0},3}.
    {move,{x,1},{x,0}}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl",
                     28}]}.
    {call_ext,1,{extfunc,erlang,binary_to_list,1}}.
    {test_heap,4,1}.
    {put_tuple2,{x,0},{list,[{x,0},{y,0},{y,1}]}}.
    {deallocate,2}.
    return.
  {label,18}.
    {line,[{location,"d:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/beam-parity-local-20261216/part-2529/next-probe/binary_fields.erl",
                     27}]}.
    {badmatch,{x,0}}.


{function, module_info, 0, 20}.
  {label,19}.
    {line,[]}.
    {func_info,{atom,binary_fields},{atom,module_info},0}.
  {label,20}.
    {move,{atom,binary_fields},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 22}.
  {label,21}.
    {line,[]}.
    {func_info,{atom,binary_fields},{atom,module_info},1}.
  {label,22}.
    {move,{x,0},{x,1}}.
    {move,{atom,binary_fields},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
