using OpenEndpoints.Merge;

namespace OpenEndpoints.Merge.Tool;

internal static class Program
{
    internal static int Main(string[] args)
    {
        if (!MergeDriver.TryParseArgs(args, out var configPath, out var outputDirectory))
        {
            Console.Error.WriteLine(
                "usage: openendpoints-merge --config <merge.json> --out <folder>"
            );
            return MergeDriver.ExitUsage;
        }

        return MergeDriver.Run(configPath!, outputDirectory!, Console.Error);
    }
}
