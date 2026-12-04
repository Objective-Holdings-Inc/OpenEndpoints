using OpenEndpoints.Merge.Documents;

namespace OpenEndpoints.Merge;

public static class MergeSession
{
    public const string OpenApiFileName = "openapi.json";
    public const string CatalogFileName = "catalog.json";
    public const string RouteTableFileName = "openendpoints.routes.json";
    public const string ReportFileName = "merge-report.json";

    public static MergeResult Execute(MergeConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var engine = new MergeEngine(configuration.Options);
        return engine.Merge(new FileDocumentSource(configuration.Documents));
    }

    public static void Write(MergeResult result, string outputDirectory)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        Directory.CreateDirectory(outputDirectory);
        File.WriteAllBytes(Path.Combine(outputDirectory, ReportFileName), result.WriteReportUtf8());
        if (!result.Succeeded)
        {
            return;
        }

        if (result.OpenApi is not null)
        {
            File.WriteAllBytes(
                Path.Combine(outputDirectory, OpenApiFileName),
                result.WriteOpenApiUtf8()
            );
        }

        if (result.Catalog is not null)
        {
            File.WriteAllBytes(
                Path.Combine(outputDirectory, CatalogFileName),
                result.WriteCatalogUtf8()
            );
        }

        if (result.RouteTable is not null)
        {
            File.WriteAllBytes(
                Path.Combine(outputDirectory, RouteTableFileName),
                result.WriteRouteTableUtf8()
            );
        }
    }
}
