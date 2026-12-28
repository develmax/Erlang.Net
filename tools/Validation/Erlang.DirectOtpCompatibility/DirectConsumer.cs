using Erlang;
using System.Security.Cryptography;
using static DirectCheckNames;

internal sealed record DirectConsumer(string Module, string ImageSha256, int Passed)
{
    internal static async Task<DirectConsumer[]> Execute(ProcessRuntime runtime, Term helpers)
    {
        var consumers = new List<DirectConsumer>();
        foreach (TupleTerm row in Cons.Items(helpers))
        {
            string name = ((Atom)row.Items[0]).Name;
            byte[] bytes = ((BitString)row.Items[1]).ToArray();
            var dependencies = Cons.Items(row.Items[2]).Cast<Atom>().Select(atom => atom.Name);
            var image = runtime.Modules.PrepareBeam(bytes, new BeamDependencySelection(dependencies));
            if (image.Name != name || runtime.Modules.PublishPreparedBeam(image).Status != BeamPublicationStatus.Published)
                throw new InvalidDataException(WrongOwner + name);
            var tests = Cons.Items(row.Items[3]).Cast<TupleTerm>().Select(item => DirectProbe.From(item)).ToArray();
            if (tests.Length != CompilerCases || tests.Any(test => test.Module != name))
                throw new InvalidDataException(Invalid);
            var observations = await DirectObservation.Observe(runtime, tests, false);
            foreach (var result in observations)
            {
                if (!result.Match)
                    throw new InvalidDataException(Mismatch + name + Environment.NewLine + result);
            }
            consumers.Add(new(name, Convert.ToHexString(SHA256.HashData(bytes)), observations.Length));
        }
        if (!consumers.Select(row => row.Module).SequenceEqual(CompilerModules))
            throw new InvalidDataException(Invalid);

        return consumers.ToArray();
    }
}
