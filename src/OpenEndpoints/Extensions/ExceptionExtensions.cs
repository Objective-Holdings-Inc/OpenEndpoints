using Microsoft.Extensions.Hosting;

namespace MinimalEndpoints.Extensions;

public static class ExceptionExtensions
{
    extension(Exception ex)
    {
        public string GetDescription(
            IHostEnvironment environment,
            bool multiLine = true,
            bool unwindException = true
        )
        {
            if (unwindException)
            {
                ex = ex.GetBaseException();
            }

            return environment.IsProduction()
                ? ex.Message
                : GetFullDescription(ex, multiLine, unwindException);
        }

        public string GetFullDescription(bool multiLine = true, bool unwindException = true)
        {
            if (unwindException)
            {
                ex = ex.GetBaseException();
            }

            return !multiLine
                ? $"{ex.Message}: {ex.StackTrace?.ReplaceLineEndings("  ") ?? "No Stack Trace"}"
                : $"Message: {ex.Message}{Environment.NewLine}Stack Trace: {ex.StackTrace ?? "No Stack Trace"}";
        }
    }
}
