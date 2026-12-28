namespace Erlang.Tests;

internal static class IntegerWorkNames
{
    internal const string Arithmetic = "runtime/beam/integer-work-instructions-exports-and-slice/";
    internal const string Branches = "runtime/beam/integer-work-guards-mirror-shifts-and-exceptions";
    internal const string Observers = "runtime/beam/integer-work-shift-observers-and-overrides";
    internal const string Module = "arithmetic_work";
    internal const string Source = ".arithmetic_work.erl";
    internal const string Image = ".arithmetic_work.beam";
    internal const string Edges = "arithmetic_edges";
    internal const string EdgeSource = ".arithmetic_edges.erl";
    internal const string EdgeImage = ".arithmetic_edges.beam";
    internal const string SourceDigest = "FC08386D900B7796AF3C55475A0B41FCF810CA8ADFC2086ABBE4537D25181C00";
    internal const string ImageDigest = "24A0DB2E3E870FA83EBA44FE44197ED132053C81F3724B89326EE2876831CE2A";
    internal const string EdgeSourceDigest = "14D5C88CBC892D6192BF7FDCD5876968B1A315E366B46A16FDD548D63F00A5E5";
    internal const string EdgeImageDigest = "F1C852270679C5BF3BA88A1518DE56FB146AE7E6C5523A3303489091C698C78F";
    internal const string Failure = "Unexpected integer reductions, value or shift dispatch.";
    internal const string Shift = "shift";
    internal const string Left = "left";
    internal const string Right = "right";
    internal const string Bsl = "bsl";
    internal const string Bsr = "bsr";
    internal const string Counter = "CumulativeReductions";
    internal const int HighBit = 950;
    internal const int Power = 960;
    internal const int FactorBit = 448;
    internal const int SignBits = 59;

    // SHA-256 of complete uncompressed OTP-29.2.1 ETF results at +S 1:1
    // and +S 2:2. Each item includes its measured reductions and value.
    internal static readonly (string Profile, string Digest)[] Profiles =
    [
        ("small", "EB892F1D2D60BB525A45281A816E097B1D742D3489F2EC8E592F9E10A503A809"),
        ("identity", "877341A894F831AE73809E5F7D885F26C1A8F494AF7C5C452ADCEB8112B77E5A"),
        ("zero", "1E87A7504A1444253018A14BB459FA86700BD0F7208AA3B5BE80D11D4C999ECA"),
        ("shifts", "95356627B2112E255466C1701BAC3C0C0A79C0776EE44E230BE763B9DAB8E880"),
        ("positive", "0643FE0B1D30DA9BD830FC7EC791926A15A8CEE186C9289BEA09CB7A33FE0099"),
        ("negative", "4944C6885470E7BCE903F748571D22B1E4164FD3E13A2F07E3AC2CD65AECA4C3"),
        ("reverse", "8723447572DA7DF421A5D4ED568E446A4F986E0BF495F52A2292D31CFF52C236"),
        ("big_small", "01FF7F7A3AE18845FCE8CA4D3339C261A8F2F7220E08EA24FEB0BF4E10B00344"),
        ("small_big", "3A2A575EDD4090587FD61C0B25D42F31F3EB0C28D9D24C5AAAB0C3D874A66453"),
        ("even_size", "870B04FC41A4D3ACA5F8E520A38EA744F7FEDE16078C746A26948FFE59989179"),
        ("cap", "96E6B353AC075B2E74D67A7736F1B4C6F4059CF87B37A6FB9E8DFEBF3D22A2ED")
    ];

    internal static readonly (string Profile, string Digest)[] EdgeProfiles =
    [
        ("guards", "8069CEC45AE2A3F52D698A2E6B039173CDE106C5A49F193D397C1F9F4BED82B7"),
        ("shift_mirror", "802BF50BAA05F85B41A24761D0B57AA8BB4499A77BF8A2205CCE70FFC9CEFECF"),
        ("exceptions", "2752B1439A57FAA0076E23047EAA01C7B4743D00A859048E1AD49B4A194FFCB3"),
        ("spec", "353052D69006ED478D82B7B09C4A9C7C12A3D4C31AA58E2079E05D42D98C47F8")
    ];
}
