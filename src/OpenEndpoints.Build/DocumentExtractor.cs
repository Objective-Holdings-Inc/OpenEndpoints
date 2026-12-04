using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;

namespace OpenEndpoints.Build;

/// <summary>
/// Reads the document constant out of a built assembly. The field default lives in the
/// metadata tables, so nothing is loaded or run.
/// </summary>
internal static class DocumentExtractor
{
    internal const string NoDocumentCode = "OE0102";
    internal const string NotAnAssemblyCode = "OE0103";
    internal const string UnsafeCode = "OE0101";

    private const string Namespace = "OpenEndpoints.Generated";
    private const string TypeName = "OpenEndpointsDocument";
    private const string FieldName = "Json";

    internal static string? Read(string assemblyPath) =>
        Read(assemblyPath, Namespace, TypeName, FieldName);

    internal static string? Read(string assemblyPath, string ns, string typeName, string fieldName)
    {
        using var stream = File.OpenRead(assemblyPath);
        try
        {
            using var reader = new PEReader(stream);
            return reader.HasMetadata
                ? Find(reader.GetMetadataReader(), ns, typeName, fieldName)
                : null;
        }
        catch (Exception e)
            when (e is OverflowException or InvalidOperationException or ArgumentOutOfRangeException
            )
        {
            throw new BadImageFormatException("the metadata is damaged: " + e.Message, e);
        }
    }

    private static string? Find(
        MetadataReader metadata,
        string ns,
        string typeName,
        string fieldName
    )
    {
        foreach (var handle in metadata.TypeDefinitions)
        {
            var type = metadata.GetTypeDefinition(handle);
            if (
                metadata.GetString(type.Name) != typeName
                || metadata.GetString(type.Namespace) != ns
            )
            {
                continue;
            }

            foreach (var fieldHandle in type.GetFields())
            {
                var field = metadata.GetFieldDefinition(fieldHandle);
                if (
                    metadata.GetString(field.Name) == fieldName
                    && field.Attributes.HasFlag(FieldAttributes.Literal)
                    && field.GetDefaultValue() is { IsNil: false } value
                    && metadata.GetConstant(value) is { TypeCode: ConstantTypeCode.String } constant
                )
                {
                    var blob = metadata.GetBlobReader(constant.Value);
                    return blob.Length % 2 == 0
                        ? blob.ReadUTF16(blob.Length)
                        : throw new BadImageFormatException(
                            "the document constant is not a UTF-16 string"
                        );
                }
            }
        }

        return null;
    }

    internal static string? Refusal(string path)
    {
        var full = Path.GetFullPath(path);
        if (Directory.Exists(full))
        {
            return "is a folder";
        }

        var folder = new DirectoryInfo(Path.GetDirectoryName(full)!);
        return new FileInfo(full).LinkTarget is not null ? "is a symbolic link"
            : folder.Exists && folder.LinkTarget is not null
                ? "is in a folder that is a symbolic link"
            : null;
    }

    internal static string? Escape(string path, string projectDir)
    {
        var project = Path.GetFullPath(projectDir)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var full = Path.GetFullPath(path);
        var prefix = project + Path.DirectorySeparatorChar;
        if (
            full.Equals(project, StringComparison.Ordinal)
            || full.StartsWith(prefix, StringComparison.Ordinal)
        )
        {
            return null;
        }

        return "escapes the project directory";
    }

    internal static bool Write(string path, string document)
    {
        var bytes = new UTF8Encoding(false).GetBytes(document);
        if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
        {
            return false;
        }

        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        _ = Directory.CreateDirectory(folder);
        var temporary = Path.Combine(
            folder,
            Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp"
        );
        try
        {
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }

        return true;
    }
}
