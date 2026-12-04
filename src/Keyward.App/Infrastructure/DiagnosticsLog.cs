using System.Globalization;
using System.Text;

namespace Keyward.App.Infrastructure;

/// <summary>
/// Append-only failure log.
///
/// It records failures only: there is no verbose tracing, and no credential, secret
/// or vault content is ever written to it. Without this an unhandled exception left
/// nothing behind but a window that disappeared.
///
/// Logging must never be the reason something fails, so every operation here is
/// best-effort and swallows its own I/O errors.
/// </summary>
internal static class DiagnosticsLog
{
    /// <summary>The file is recycled past this size so it cannot grow without bound.</summary>
    private const long MaximumBytes = 512 * 1024;

    private static readonly Lock Gate = new();
    private static readonly Lazy<string?> LazyPath = new(ResolvePath);

    /// <summary>Full path of the log, or <c>null</c> when it could not be created.</summary>
    internal static string? FilePath => LazyPath.Value;

    internal static void Record(string context, Exception? exception)
    {
        if (exception is null)
        {
            Record(context, "Excepción sin detalle.");
            return;
        }

        var builder = new StringBuilder();
        builder.Append(exception.GetType().FullName).Append(": ").AppendLine(exception.Message);

        if (!string.IsNullOrEmpty(exception.StackTrace))
        {
            builder.AppendLine(exception.StackTrace);
        }

        for (Exception? inner = exception.InnerException; inner is not null; inner = inner.InnerException)
        {
            builder.Append("--> ").Append(inner.GetType().FullName).Append(": ").AppendLine(inner.Message);

            if (!string.IsNullOrEmpty(inner.StackTrace))
            {
                builder.AppendLine(inner.StackTrace);
            }
        }

        Record(context, builder.ToString());
    }

    internal static void Record(string context, string message)
    {
        string? path = FilePath;

        if (path is null)
        {
            return;
        }

        string entry = string.Create(
            CultureInfo.InvariantCulture,
            $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}] {context}{Environment.NewLine}{message}{Environment.NewLine}");

        try
        {
            lock (Gate)
            {
                var file = new FileInfo(path);

                if (file.Exists && file.Length > MaximumBytes)
                {
                    File.WriteAllText(path, string.Empty);
                }

                File.AppendAllText(path, entry, Encoding.UTF8);
            }
        }
        catch (IOException)
        {
            // A log that cannot be written is not worth an exception of its own.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static string? ResolvePath()
    {
        try
        {
            string directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Keyward",
                "logs");

            Directory.CreateDirectory(directory);

            return Path.Combine(directory, "keyward.log");
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
