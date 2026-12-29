// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Extensions;

public static class ExceptionExtensions
{
    extension(Exception ex)
    {
        public string GetDescription(
            bool detailed,
            bool multiLine = true,
            bool unwindException = true
        )
        {
            if (unwindException)
            {
                ex = ex.GetBaseException();
            }

            return detailed ? GetFullDescription(ex, multiLine, unwindException) : ex.Message;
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
