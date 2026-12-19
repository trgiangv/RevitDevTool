using System.Security.Cryptography;
using System.Text;

namespace DevTools.Testing.Host.Loading.Generation;

internal static class TestingGenerationPublisher
{
    private const byte FormatVersion = 1;
    private const int BufferSize = 81920;

    internal static void CopyFile(string sourcePath, string destinationPath)
    {
        using var source = OpenSource(sourcePath);
        using var destination = CreateDestination(destinationPath);
        source.CopyTo(destination);
    }

    /// <summary>
    /// Copies every file once and feeds the same bytes to the generation hash, in canonical
    /// path order, so the returned ID names the copied content.
    /// </summary>
    internal static string CopyAndHash(
        IEnumerable<(string RelativePath, string SourcePath, string DestinationPath)> files,
        Action<string>? afterFileCopied = null)
    {
        var ordered = files
            .Select(file => (CanonicalPath: file.RelativePath.ToLowerInvariant(), file.SourcePath, file.DestinationPath))
            .OrderBy(static file => file.CanonicalPath, StringComparer.Ordinal)
            .ToList();

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData([FormatVersion]);
        var buffer = new byte[BufferSize];

        foreach (var file in ordered)
        {
            var pathBytes = Encoding.UTF8.GetBytes(file.CanonicalPath);
            AppendLittleEndian(hash, checked((uint)pathBytes.Length), 4);
            hash.AppendData(pathBytes);

            using (var source = OpenSource(file.SourcePath))
            using (var destination = CreateDestination(file.DestinationPath))
            {
                AppendLittleEndian(hash, (ulong)source.Length, 8);
                int read;
                while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    hash.AppendData(buffer, 0, read);
                    destination.Write(buffer, 0, read);
                }
            }

            afterFileCopied?.Invoke(file.SourcePath);
        }

        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    internal static void Publish(string stagingDirectory, string shadowDirectory)
    {
        for (var attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                Directory.Move(stagingDirectory, shadowDirectory);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (Directory.Exists(shadowDirectory))
                    return;

                if (attempt < 3)
                {
                    Thread.Sleep(25 * (attempt + 1));
                    continue;
                }

                CopyAfterMoveFailures(stagingDirectory, shadowDirectory);
            }
        }
    }

    private static void CopyAfterMoveFailures(string stagingDirectory, string shadowDirectory)
    {
        try
        {
            CopyDirectory(stagingDirectory, shadowDirectory);
        }
        catch (Exception)
        {
            TryDeleteDirectory(shadowDirectory);
            throw;
        }
    }

    internal static void CopyDirectory(string sourceDirectory, string destinationDirectory)
    {
        Directory.CreateDirectory(destinationDirectory);
        foreach (var directory in Directory.EnumerateDirectories(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            var relative = TestingGenerationFiles.GetRelativePath(sourceDirectory, directory);
            Directory.CreateDirectory(Path.Combine(destinationDirectory, relative));
        }

        foreach (var file in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            var relative = TestingGenerationFiles.GetRelativePath(sourceDirectory, file);
            CopyFile(file, Path.Combine(destinationDirectory, relative));
        }
    }

    private static FileStream OpenSource(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, BufferSize);

    private static FileStream CreateDestination(string path)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        return new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, BufferSize);
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (Exception)
        {
            // ignore
        }
    }

    private static void AppendLittleEndian(IncrementalHash hash, ulong value, int byteCount)
    {
        var bytes = new byte[byteCount];
        for (var i = 0; i < byteCount; i++)
            bytes[i] = (byte)(value >> (8 * i));
        hash.AppendData(bytes);
    }
}
