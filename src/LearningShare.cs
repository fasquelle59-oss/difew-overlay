using System.IO;
using System.IO.Compression;

namespace Vigie;

internal sealed record LearningShareResult(int Games, string[] Archives);

internal static class LearningShare
{
    private const long ArchiveTarget = 4L * 1024 * 1024;
    private const long MaxUncompressed = 96L * 1024 * 1024;

    internal static LearningShareResult Create(string source, string destination, long archiveTarget = ArchiveTarget)
    {
        var files = new DirectoryInfo(source);
        if (!files.Exists) return new(0, []);
        var games = files.EnumerateFiles("partie-*.json")
            .Where(file => file.Length > 0 && file.Name.Length == 44 &&
                file.Name.AsSpan(7, 32).IndexOfAnyExcept("0123456789abcdefABCDEF") == -1)
            .OrderBy(file => file.LastWriteTimeUtc).ThenBy(file => file.Name, StringComparer.Ordinal).ToArray();
        if (games.Length == 0) return new(0, []);
        Directory.CreateDirectory(destination);
        var prepared = new List<string>();
        var group = new List<FileInfo>();
        long bytes = 0;
        foreach (var game in games)
        {
            if (group.Count == 100 || group.Count > 0 && bytes + game.Length > MaxUncompressed)
            {
                Pack([.. group]);
                group.Clear();
                bytes = 0;
            }
            group.Add(game);
            bytes += game.Length;
        }
        Pack([.. group]);

        var final = prepared.Select((archive, index) =>
        {
            string name = prepared.Count == 1 ? "IA-parties.zip" : $"IA-parties-{index + 1:D2}.zip";
            string path = Path.Combine(destination, name);
            File.Move(archive, path);
            return path;
        }).ToArray();
        return new(games.Length, final);

        void Pack(FileInfo[] batch)
        {
            string temporary = Path.Combine(destination, $"{Guid.NewGuid():N}.tmp");
            using (var zip = ZipFile.Open(temporary, ZipArchiveMode.Create))
                foreach (var file in batch)
                    zip.CreateEntryFromFile(file.FullName, $"IA/Parties/{file.Name}", CompressionLevel.SmallestSize);
            if (new FileInfo(temporary).Length <= archiveTarget || batch.Length == 1)
            {
                prepared.Add(temporary);
                return;
            }
            File.Delete(temporary);
            int middle = batch.Length / 2;
            Pack(batch[..middle]);
            Pack(batch[middle..]);
        }
    }
}
