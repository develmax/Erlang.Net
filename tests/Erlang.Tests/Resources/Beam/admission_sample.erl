%% All three exported names occur in AtU8. Four payload atoms are only in LitT.
-module(admission_sample).
-export([admit_key_a/0, admit_key_b/0, admit_key_c/0]).

admit_key_a() -> ok.
admit_key_b() -> {admit_value_1,admit_value_2}.
admit_key_c() -> {admit_value_3,admit_value_4}.
