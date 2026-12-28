// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/erl_features.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using static Erlang.ErlFeatureTerms;
using static Erlang.Term;

namespace Erlang;

// The feature_specs/0 and test_features/0 clauses describe distinct worlds.
// Construct fresh terms in the selecting VM's atom scope.
internal sealed record ErlFeatureDefinition(
    string Name,
    string Summary,
    string Help,
    string State,
    (string State, int Release)[] Releases,
    string[] Words
)
{
    private static readonly ErlFeatureDefinition[] ReleaseFeatures =
    [
        new(
            "maybe_expr",
            "Value based error handling (EEP49)",
            "Implementation of the maybe expression proposed in EEP49 -- Value based error handling.",
            Approved,
            [(Experimental, 25), (Approved, 27)],
            ["maybe", "else"]
        ),
        new(
            "compr_assign",
            "Assignment in comprehensions (EEP77)",
            "Implementation of '=' assignments in comprehensions proposed in EEP77.",
            Experimental,
            [(Experimental, 29)],
            []
        )
    ];

    private static readonly ErlFeatureDefinition[] TestFeatures =
    [
        new(
            "experimental_ftr_1",
            "Experimental test feature #1",
            "Test feature in the experimental state. It is disabled by default, but can be enabled.",
            Experimental,
            [(Experimental, 24)],
            ["ifn"]
        ),
        new(
            "experimental_ftr_2",
            "Experimental test features #2",
            "Test feature in experimental state. It is disabled by default, but can be enabled.",
            Experimental,
            [(Experimental, 25)],
            ["while", "until"]
        ),
        new(
            "approved_ftr_1",
            "Approved test feature #1",
            "Test feature in the approved state.  It is on by default and can be disabled.",
            Approved,
            [(Experimental, 24), (Approved, 25)],
            []
        ),
        new(
            "approved_ftr_2",
            "Approved test feature #2",
            "Test feature in the approved state. It is enabled by default, but can still be disabled.",
            Approved,
            [(Experimental, 24), (Approved, 25)],
            ["unless"]
        ),
        new(
            "permanent_ftr",
            "Permanent test feature",
            "Test feature in the permanent state.  This means it is on by default and cannot be disabled.  It is now a permanent part of Erlang/OTP.",
            Permanent,
            [(Experimental, 17), (Approved, 18), (Permanent, 19)],
            []
        ),
        new(
            "rejected_ftr",
            "Rejected test feature.",
            "Test feature existing only to end up as rejected. It is not available and cannot be enabled. This should be the only trace of it",
            Rejected,
            [(Experimental, 24), (Rejected, 25)],
            ["inline", "return", "set"]
        )
    ];

    private MapTerm Information()
    {
        var fields = new Dictionary<Term, Term>
        {
            [A(ErlFeatureNames.Short)] = Term.String(Summary),
            [A(Description)] = Term.String(Help),
            [A(Status)] = A(State),
            [A(ErlFeatureNames.Keywords)] = Cons.From(Words.Select(word => (Term)A(word))),
            [A(ErlFeatureTerms.Type)] = A(Extension)
        };
        foreach (var (state, release) in Releases)
            fields.Add(A(state), I(release));

        return new MapTerm(fields);
    }

    internal static MapTerm Build(bool tests)
        => new((tests ? TestFeatures : ReleaseFeatures).Select(item =>
            new KeyValuePair<Term, Term>(A(item.Name), item.Information())));
}
