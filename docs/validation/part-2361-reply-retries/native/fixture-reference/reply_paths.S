{module, reply_paths}.  %% version = 0

{exports, [{module_info,0},{module_info,1},{pull,2},{push,2},{unsafe_pull,2}]}.

{attributes, []}.

{labels, 37}.


{function, push, 2, 2}.
  {label,1}.
    {line,[{location,"artifacts/beam-local/part-2361/reply_paths.erl",6}]}.
    {func_info,{atom,reply_paths},{atom,push},2}.
  {label,2}.
    {test,is_tagged_tuple,{f,1},[{x,0},3,{atom,req}]}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {test,is_eq_exact,{f,1},[{x,2},{atom,sample}]}.
    {allocate_heap,0,2,2}.
    {put_list,{integer,11},{x,1},{x,1}}.
    {get_tuple_element,{x,0},2,{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2361/reply_paths.erl",7}]}.
    {call,2,{f,13}}. % ask/2
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_union,
         {t_atom,[none]},
         none,none,
         [{{2,{t_atom,[failed]}},
           {t_tuple,2,true,
            #{1 => {t_atom,[failed]},2 => {t_atom,[permanent,transient]}}}},
          {{2,{t_atom,[found]}},
           {t_tuple,2,true,
            #{1 => {t_atom,[found]},
              2 =>
               {t_union,none,nil,none,
                [{{2,{t_integer,{0,0}}},
                  {t_tuple,2,true,
                   #{1 => {t_integer,{0,0}},2 => {t_atom,[x]}}}},
                 {{2,{t_integer,{2,2}}},
                  {t_tuple,2,true,
                   #{1 => {t_integer,{2,2}},2 => {t_atom,[y]}}}}],
                none,none}}}}],
         none,none}}]}}.
    {test,is_tagged_tuple,
        {f,3},
        [{tr,{x,0},
             {t_union,
                 {t_atom,[none]},
                 none,none,
                 [{{2,{t_atom,[failed]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[failed]},
                         2 => {t_atom,[permanent,transient]}}}},
                  {{2,{t_atom,[found]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[found]},
                         2 =>
                             {t_union,none,nil,none,
                                 [{{2,{t_integer,{0,0}}},
                                   {t_tuple,2,true,
                                       #{1 => {t_integer,{0,0}},
                                         2 => {t_atom,[x]}}}},
                                  {{2,{t_integer,{2,2}}},
                                   {t_tuple,2,true,
                                       #{1 => {t_integer,{2,2}},
                                         2 => {t_atom,[y]}}}}],
                                 none,none}}}}],
                 none,none}},
         2,
         {atom,found}]}.
    {move,{atom,sent},{x,0}}.
    {deallocate,0}.
    return.
  {label,3}.
    {deallocate,0}.
    return.


{function, pull, 2, 5}.
  {label,4}.
    {line,[{location,"artifacts/beam-local/part-2361/reply_paths.erl",11}]}.
    {func_info,{atom,reply_paths},{atom,pull},2}.
  {label,5}.
    {test,is_tagged_tuple,{f,4},[{x,0},3,{atom,req}]}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {test,is_eq_exact,{f,4},[{x,2},{atom,sample}]}.
    {test,is_integer,{f,4},[{x,1}]}.
    {test,is_ge,{f,4},[{tr,{x,1},{t_integer,any}},{integer,0}]}.
    {test,is_ge,{f,11},[{integer,511},{tr,{x,1},{t_integer,{0,'+inf'}}}]}.
    {line,[{location,"artifacts/beam-local/part-2361/reply_paths.erl",13}]}.
    {bs_create_bin,{f,0},
                   0,2,8,
                   {x,2},
                   {list,[{atom,string},
                          0,8,nil,
                          {string,<<"!">>},
                          {integer,1},
                          {atom,integer},
                          2,1,nil,
                          {tr,{x,1},{t_integer,{0,511}}},
                          {integer,16}]}}.
    {allocate,3,3}.
    {move,{x,2},{y,1}}.
    {move,{x,1},{y,2}}.
    {get_tuple_element,{x,0},2,{y,0}}.
    {move,{x,2},{x,1}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2361/reply_paths.erl",14}]}.
    {call,2,{f,13}}. % ask/2
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_union,
         {t_atom,[none]},
         none,none,
         [{{2,{t_atom,[failed]}},
           {t_tuple,2,true,
            #{1 => {t_atom,[failed]},2 => {t_atom,[permanent,transient]}}}},
          {{2,{t_atom,[found]}},
           {t_tuple,2,true,
            #{1 => {t_atom,[found]},
              2 =>
               {t_union,none,nil,none,
                [{{2,{t_integer,{0,0}}},
                  {t_tuple,2,true,
                   #{1 => {t_integer,{0,0}},2 => {t_atom,[x]}}}},
                 {{2,{t_integer,{2,2}}},
                  {t_tuple,2,true,
                   #{1 => {t_integer,{2,2}},2 => {t_atom,[y]}}}}],
                none,none}}}}],
         none,none}}]}}.
    {test,is_tuple,
        {f,10},
        [{tr,{x,0},
             {t_union,
                 {t_atom,[none]},
                 none,none,
                 [{{2,{t_atom,[failed]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[failed]},
                         2 => {t_atom,[permanent,transient]}}}},
                  {{2,{t_atom,[found]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[found]},
                         2 =>
                             {t_union,none,nil,none,
                                 [{{2,{t_integer,{0,0}}},
                                   {t_tuple,2,true,
                                       #{1 => {t_integer,{0,0}},
                                         2 => {t_atom,[x]}}}},
                                  {{2,{t_integer,{2,2}}},
                                   {t_tuple,2,true,
                                       #{1 => {t_integer,{2,2}},
                                         2 => {t_atom,[y]}}}}],
                                 none,none}}}}],
                 none,none}}]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {test,is_eq_exact,{f,7},[{x,1},{atom,found}]}.
    {test,is_tuple,
          {f,10},
          [{tr,{x,2},
               {t_union,none,nil,none,
                        [{{2,{t_integer,{0,0}}},
                          {t_tuple,2,true,
                                   #{1 => {t_integer,{0,0}},
                                     2 => {t_atom,[x]}}}},
                         {{2,{t_integer,{2,2}}},
                          {t_tuple,2,true,
                                   #{1 => {t_integer,{2,2}},
                                     2 => {t_atom,[y]}}}}],
                        none,none}}]}.
    {get_tuple_element,{x,2},0,{x,0}}.
    {test,is_eq_exact,{f,6},[{tr,{x,0},{t_integer,{0,2}}},{integer,0}]}.
    {test,is_eq_exact,{f,8},[{tr,{y,2},{t_integer,{0,511}}},{integer,0}]}.
  {label,6}.
    {test_heap,3,3}.
    {get_tuple_element,{x,2},1,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,data},{x,0}]}}.
    {deallocate,3}.
    return.
  {label,7}.
    {test,is_eq_exact,
          {f,10},
          [{tr,{x,2},{t_atom,[permanent,transient]}},{atom,transient}]}.
    {line,[{location,"artifacts/beam-local/part-2361/reply_paths.erl",18}]}.
    {call_ext,0,{extfunc,erlang,garbage_collect,0}}.
    {move,{y,1},{x,1}}.
    {move,{y,0},{x,0}}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {line,[{location,"artifacts/beam-local/part-2361/reply_paths.erl",19}]}.
    {call,2,{f,13}}. % ask/2
    {'%',
     {var_info,
      {x,0},
      [{type,
        {t_union,
         {t_atom,[none]},
         none,none,
         [{{2,{t_atom,[failed]}},
           {t_tuple,2,true,
            #{1 => {t_atom,[failed]},2 => {t_atom,[permanent,transient]}}}},
          {{2,{t_atom,[found]}},
           {t_tuple,2,true,
            #{1 => {t_atom,[found]},
              2 =>
               {t_union,none,nil,none,
                [{{2,{t_integer,{0,0}}},
                  {t_tuple,2,true,
                   #{1 => {t_integer,{0,0}},2 => {t_atom,[x]}}}},
                 {{2,{t_integer,{2,2}}},
                  {t_tuple,2,true,
                   #{1 => {t_integer,{2,2}},2 => {t_atom,[y]}}}}],
                none,none}}}}],
         none,none}}]}}.
    {test,is_tagged_tuple,
        {f,10},
        [{tr,{x,0},
             {t_union,
                 {t_atom,[none]},
                 none,none,
                 [{{2,{t_atom,[failed]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[failed]},
                         2 => {t_atom,[permanent,transient]}}}},
                  {{2,{t_atom,[found]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[found]},
                         2 =>
                             {t_union,none,nil,none,
                                 [{{2,{t_integer,{0,0}}},
                                   {t_tuple,2,true,
                                       #{1 => {t_integer,{0,0}},
                                         2 => {t_atom,[x]}}}},
                                  {{2,{t_integer,{2,2}}},
                                   {t_tuple,2,true,
                                       #{1 => {t_integer,{2,2}},
                                         2 => {t_atom,[y]}}}}],
                                 none,none}}}}],
                 none,none}},
         2,
         {atom,found}]}.
    {get_tuple_element,{x,0},1,{x,1}}.
    {test,is_tuple,
          {f,10},
          [{tr,{x,1},
               {t_union,none,nil,none,
                        [{{2,{t_integer,{0,0}}},
                          {t_tuple,2,true,
                                   #{1 => {t_integer,{0,0}},
                                     2 => {t_atom,[x]}}}},
                         {{2,{t_integer,{2,2}}},
                          {t_tuple,2,true,
                                   #{1 => {t_integer,{2,2}},
                                     2 => {t_atom,[y]}}}}],
                        none,none}}]}.
    {get_tuple_element,{x,1},0,{x,0}}.
    {test,is_eq_exact,{f,9},[{tr,{x,0},{t_integer,{0,2}}},{integer,0}]}.
    {test,is_ne_exact,{f,9},[{tr,{y,2},{t_integer,{0,511}}},{integer,0}]}.
  {label,8}.
    {move,{atom,empty},{x,0}}.
    {deallocate,3}.
    return.
  {label,9}.
    {test_heap,3,2}.
    {get_tuple_element,{x,1},1,{x,0}}.
    {put_tuple2,{x,0},{list,[{atom,data},{x,0}]}}.
    {deallocate,3}.
    return.
  {label,10}.
    {deallocate,3}.
    return.
  {label,11}.
    {move,{atom,range},{x,0}}.
    return.


{function, ask, 2, 13}.
  {label,12}.
    {line,[{location,"artifacts/beam-local/part-2361/reply_paths.erl",28}]}.
    {func_info,{atom,reply_paths},{atom,ask},2}.
  {label,13}.
    {'%',{var_info,{x,1},
                   [{type,{t_union,none,
                                   {t_cons,any,any},
                                   none,none,none,
                                   {t_bitstring,8,false}}}]}}.
    {select_val,{x,0},
                {f,19},
                {list,[{atom,a},
                       {f,18},
                       {atom,b},
                       {f,17},
                       {atom,c},
                       {f,16},
                       {atom,d},
                       {f,15},
                       {atom,e},
                       {f,14}]}}.
  {label,14}.
    {move,{literal,{failed,permanent}},{x,0}}.
    return.
  {label,15}.
    {move,{literal,{failed,transient}},{x,0}}.
    return.
  {label,16}.
    {move,{literal,{found,[]}},{x,0}}.
    return.
  {label,17}.
    {move,{literal,{found,{2,y}}},{x,0}}.
    return.
  {label,18}.
    {move,{literal,{found,{0,x}}},{x,0}}.
    return.
  {label,19}.
    {move,{atom,none},{x,0}}.
    return.


{function, unsafe_pull, 2, 21}.
  {label,20}.
    {line,[{location,"artifacts/beam-local/part-2361/reply_paths.erl",34}]}.
    {func_info,{atom,reply_paths},{atom,unsafe_pull},2}.
  {label,21}.
    {test,is_tagged_tuple,{f,20},[{x,0},3,{atom,req}]}.
    {get_tuple_element,{x,0},1,{x,2}}.
    {test,is_eq_exact,{f,20},[{x,2},{atom,sample}]}.
    {test,is_integer,{f,20},[{x,1}]}.
    {test,is_ge,{f,20},[{tr,{x,1},{t_integer,any}},{integer,0}]}.
    {test,is_ge,{f,25},[{integer,511},{tr,{x,1},{t_integer,{0,'+inf'}}}]}.
    {line,[{location,"artifacts/beam-local/part-2361/reply_paths.erl",36}]}.
    {bs_create_bin,{f,0},
                   0,2,8,
                   {x,1},
                   {list,[{atom,string},
                          0,8,nil,
                          {string,<<"!">>},
                          {integer,1},
                          {atom,integer},
                          2,1,nil,
                          {tr,{x,1},{t_integer,{0,511}}},
                          {integer,16}]}}.
    {allocate,2,2}.
    {move,{x,1},{y,1}}.
    {get_tuple_element,{x,0},2,{y,0}}.
    {move,{y,0},{x,0}}.
    {line,[{location,"artifacts/beam-local/part-2361/reply_paths.erl",37}]}.
    {call,2,{f,27}}. % other/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,
                     {t_atom,[none]},
                     none,none,
                     [{{1,{t_atom,[found]}},
                       {t_tuple,1,true,#{1 => {t_atom,[found]}}}},
                      {{2,{t_atom,[failed]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[failed]},
                             2 => {t_atom,[transient]}}}},
                      {{2,{t_atom,[found]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[found]},
                             2 =>
                                 {t_tuple,2,true,
                                     #{1 => {t_integer,{1,1}},
                                       2 => {t_atom,[a]}}}}}},
                      {{2,{t_atom,[third]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[third]},
                             2 => {t_atom,[transient]}}}}],
                     none,none}}]}}.
    {test,is_tuple,
        {f,24},
        [{tr,{x,0},
             {t_union,
                 {t_atom,[none]},
                 none,none,
                 [{{1,{t_atom,[found]}},
                   {t_tuple,1,true,#{1 => {t_atom,[found]}}}},
                  {{2,{t_atom,[failed]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[failed]},2 => {t_atom,[transient]}}}},
                  {{2,{t_atom,[found]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[found]},
                         2 =>
                             {t_tuple,2,true,
                                 #{1 => {t_integer,{1,1}},
                                   2 => {t_atom,[a]}}}}}},
                  {{2,{t_atom,[third]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[third]},2 => {t_atom,[transient]}}}}],
                 none,none}}]}.
    {test,test_arity,{f,24},[{x,0},2]}.
    {get_tuple_element,{x,0},0,{x,1}}.
    {select_val,{tr,{x,1},{t_atom,[failed,found,third]}},
                {f,24},
                {list,[{atom,failed},{f,23},{atom,found},{f,22}]}}.
  {label,22}.
    {move,{literal,{data,a}},{x,0}}.
    {deallocate,2}.
    return.
  {label,23}.
    {line,[{location,"artifacts/beam-local/part-2361/reply_paths.erl",41}]}.
    {call_ext,0,{extfunc,erlang,garbage_collect,0}}.
    {move,{y,1},{x,1}}.
    {move,{y,0},{x,0}}.
    {init_yregs,{list,[{y,0},{y,1}]}}.
    {line,[{location,"artifacts/beam-local/part-2361/reply_paths.erl",42}]}.
    {call,2,{f,27}}. % other/2
    {'%',
        {var_info,
            {x,0},
            [{type,
                 {t_union,
                     {t_atom,[none]},
                     none,none,
                     [{{1,{t_atom,[found]}},
                       {t_tuple,1,true,#{1 => {t_atom,[found]}}}},
                      {{2,{t_atom,[failed]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[failed]},
                             2 => {t_atom,[transient]}}}},
                      {{2,{t_atom,[found]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[found]},
                             2 =>
                                 {t_tuple,2,true,
                                     #{1 => {t_integer,{1,1}},
                                       2 => {t_atom,[a]}}}}}},
                      {{2,{t_atom,[third]}},
                       {t_tuple,2,true,
                           #{1 => {t_atom,[third]},
                             2 => {t_atom,[transient]}}}}],
                     none,none}}]}}.
    {test,is_tagged_tuple,
        {f,24},
        [{tr,{x,0},
             {t_union,
                 {t_atom,[none]},
                 none,none,
                 [{{1,{t_atom,[found]}},
                   {t_tuple,1,true,#{1 => {t_atom,[found]}}}},
                  {{2,{t_atom,[failed]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[failed]},2 => {t_atom,[transient]}}}},
                  {{2,{t_atom,[found]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[found]},
                         2 =>
                             {t_tuple,2,true,
                                 #{1 => {t_integer,{1,1}},
                                   2 => {t_atom,[a]}}}}}},
                  {{2,{t_atom,[third]}},
                   {t_tuple,2,true,
                       #{1 => {t_atom,[third]},2 => {t_atom,[transient]}}}}],
                 none,none}},
         2,
         {atom,found}]}.
    {move,{literal,{data,a}},{x,0}}.
    {deallocate,2}.
    return.
  {label,24}.
    {deallocate,2}.
    return.
  {label,25}.
    {move,{atom,range},{x,0}}.
    return.


{function, other, 2, 27}.
  {label,26}.
    {line,[{location,"artifacts/beam-local/part-2361/reply_paths.erl",51}]}.
    {func_info,{atom,reply_paths},{atom,other},2}.
  {label,27}.
    {'%',{var_info,{x,1},[{type,{t_bitstring,8,false}}]}}.
    {select_val,{x,0},
                {f,32},
                {list,[{atom,a},
                       {f,31},
                       {atom,b},
                       {f,30},
                       {atom,c},
                       {f,29},
                       {atom,d},
                       {f,28}]}}.
  {label,28}.
    {move,{literal,{failed,transient}},{x,0}}.
    return.
  {label,29}.
    {move,{literal,{found}},{x,0}}.
    return.
  {label,30}.
    {move,{literal,{third,transient}},{x,0}}.
    return.
  {label,31}.
    {move,{literal,{found,{1,a}}},{x,0}}.
    return.
  {label,32}.
    {move,{atom,none},{x,0}}.
    return.


{function, module_info, 0, 34}.
  {label,33}.
    {line,[]}.
    {func_info,{atom,reply_paths},{atom,module_info},0}.
  {label,34}.
    {move,{atom,reply_paths},{x,0}}.
    {call_ext_only,1,{extfunc,erlang,get_module_info,1}}.


{function, module_info, 1, 36}.
  {label,35}.
    {line,[]}.
    {func_info,{atom,reply_paths},{atom,module_info},1}.
  {label,36}.
    {move,{x,0},{x,1}}.
    {move,{atom,reply_paths},{x,0}}.
    {call_ext_only,2,{extfunc,erlang,get_module_info,2}}.
