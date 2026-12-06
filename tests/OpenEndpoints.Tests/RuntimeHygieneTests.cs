using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using OpenEndpoints.Abstractions.Exceptions;
using OpenEndpoints.Extensions;
using OpenEndpoints.StartupExtensions;
using TUnit.Assertions;
using TUnit.Core;

namespace OpenEndpoints.Tests;

public sealed class RuntimeHygieneTests
{
    private const string SENSITIVE_TOKEN = "record-123-A";

    [Test]
    public async Task ProcessException_with_detail_off_copies_no_exception_text(
        CancellationToken cancellationToken
    )
    {
        Exception[] exceptions =
        [
            new UnauthorizedAccessException($"Denied {SENSITIVE_TOKEN}."),
            new NotFoundException($"No {SENSITIVE_TOKEN}."),
            new ConflictException($"Duplicate {SENSITIVE_TOKEN}."),
            new InvalidOperationException($"Document '{SENSITIVE_TOKEN}' is not valid."),
            new AggregateException(new NotFoundException($"No {SENSITIVE_TOKEN}.")),
            new AggregateException(new ConflictException($"Duplicate {SENSITIVE_TOKEN}.")),
            new AggregateException(new UnauthorizedAccessException($"Denied {SENSITIVE_TOKEN}.")),
            new AggregateException(new InvalidOperationException($"Bad {SENSITIVE_TOKEN}.")),
        ];

        foreach (var exception in exceptions)
        {
            var body = await BodyOf(exception.ProcessException(detailed: false), cancellationToken);

            await Assert.That(body).DoesNotContain(SENSITIVE_TOKEN);
            await Assert.That(body).DoesNotContain(exception.GetType().Name);
        }
    }

    [Test]
    public async Task ProcessException_with_detail_on_keeps_the_exception_text(
        CancellationToken cancellationToken
    )
    {
        var body = await BodyOf(
            new NotFoundException($"No {SENSITIVE_TOKEN}.").ProcessException(detailed: true),
            cancellationToken
        );

        await Assert.That(body).Contains(SENSITIVE_TOKEN);
    }

    [Test]
    public async Task DetailedErrors_set_before_registration_is_kept(
        CancellationToken cancellationToken
    )
    {
        _ = cancellationToken;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new ProductionEnvironment());
        services.Configure<OpenEndpointsOptions>(static options => options.DetailedErrors = true);
        services.AddOpenEndpointsCore();
        await using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<OpenEndpointsOptions>>().Value;

        await Assert.That(options.DetailedErrors).IsTrue();
    }

    [Test]
    public async Task DetailedErrors_defaults_to_the_development_environment(
        CancellationToken cancellationToken
    )
    {
        _ = cancellationToken;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new ProductionEnvironment());
        services.AddOpenEndpointsCore();
        await using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<OpenEndpointsOptions>>().Value;

        await Assert.That(options.DetailedErrors).IsFalse();
    }

    [Test]
    public async Task DetailedErrors_set_by_the_registration_callback_wins(
        CancellationToken cancellationToken
    )
    {
        _ = cancellationToken;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new ProductionEnvironment());
        services.AddOpenEndpointsCore(static options => options.DetailedErrors = true);
        services.AddOpenEndpointsCore();
        await using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<OpenEndpointsOptions>>().Value;

        await Assert.That(options.DetailedErrors).IsTrue();
        await Assert
            .That(
                provider.GetServices<Microsoft.AspNetCore.Diagnostics.IExceptionHandler>().Count()
            )
            .IsEqualTo(1);
    }

    private static async Task<string> BodyOf(IResult result, CancellationToken cancellationToken)
    {
        using var body = new MemoryStream();
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection()
                .AddLogging()
                .AddProblemDetails()
                .BuildServiceProvider(),
        };
        context.Response.Body = body;
        await result.ExecuteAsync(context);
        await body.FlushAsync(cancellationToken);
        return System.Text.Encoding.UTF8.GetString(body.ToArray());
    }

    private sealed class ProductionEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "OpenEndpoints.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
