using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Scanner
{
    static class FileProcessor
    {
        public static void CopyOriginal(string sourcePath, string outputFolder)
        {
            string dest = GetDestPath(sourcePath, outputFolder, "originals");
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            File.Copy(sourcePath, dest, overwrite: true);
        }

        public static string WriteRedacted(string sourcePath, string content,
            IEnumerable<string> words, string outputFolder)
        {
            string dest = GetDestPath(sourcePath, outputFolder, "redacted");
            Directory.CreateDirectory(Path.GetDirectoryName(dest));

            string redacted = content;
            foreach (var word in words)
                redacted = Regex.Replace(redacted, Regex.Escape(word), "*******",
                    RegexOptions.IgnoreCase);

            File.WriteAllText(dest, redacted, Encoding.UTF8);
            return dest;
        }

        public static string GetDestPath(string fullPath, string outputFolder, string subDir)
        {
            string rel = fullPath
                .Replace(":\\", "_drive\\")
                .Replace(":/", "_drive/")
                .TrimStart('\\', '/');

            return Path.Combine(outputFolder, subDir, rel);
        }
    }
}
