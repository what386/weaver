using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Weaver.Services;

public sealed class ThreeMFCompiler
{
    /// <summary>
    /// Copies a template and replaces the G-code for the selected plate at its existing archive path.
    /// </summary>
    public byte[] CompileMultiJob(
        string compiledGCode,
        byte[] template3MF,
        string gcodePath)
    {
        using var sourceStream = new MemoryStream(template3MF);
        using var outputStream = new MemoryStream();
        var checksumPath = gcodePath + ".md5";
        var gcodeBytes = Encoding.UTF8.GetBytes(compiledGCode);

        using (var sourceArchive = new ZipArchive(sourceStream, ZipArchiveMode.Read))
        using (var outputArchive = new ZipArchive(outputStream, ZipArchiveMode.Create, true))
        {
            if (sourceArchive.GetEntry(gcodePath) == null)
                throw new InvalidDataException($"Template G-code entry '{gcodePath}' was not found.");

            foreach (var entry in sourceArchive.Entries)
            {
                if (entry.FullName == gcodePath || entry.FullName == checksumPath)
                    continue;

                var newEntry = outputArchive.CreateEntry(entry.FullName, CompressionLevel.Optimal);
                using var sourceEntryStream = entry.Open();
                using var newEntryStream = newEntry.Open();
                sourceEntryStream.CopyTo(newEntryStream);
            }

            AddEntry(outputArchive, gcodePath, gcodeBytes);
            var checksum = Convert.ToHexString(MD5.HashData(gcodeBytes));
            AddEntry(outputArchive, checksumPath, Encoding.ASCII.GetBytes(checksum));
        }

        return outputStream.ToArray();
    }

    private static void AddEntry(ZipArchive archive, string path, byte[] content)
    {
        var entry = archive.CreateEntry(path, CompressionLevel.Optimal);
        using var stream = entry.Open();
        stream.Write(content);
    }
}
