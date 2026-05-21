using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Scanner
{
    static class ReportGenerator
    {
        public static string Generate(List<ScanResult> results,
            Dictionary<string, int> globalStats, string outputFolder)
        {
            string path = Path.Combine(outputFolder,
                $"report_{DateTime.Now:yyyyMMdd_HHmmss}.txt");

            var sb = new StringBuilder();
            var sep = new string('=', 60);

            sb.AppendLine(sep);
            sb.AppendLine("   ЗВІТ СКАНУВАННЯ ЗАБОРОНЕНИХ СЛІВ");
            sb.AppendLine($"   Дата: {DateTime.Now:dd.MM.yyyy HH:mm:ss}");
            sb.AppendLine(sep);
            sb.AppendLine();

            sb.AppendLine("ЗАГАЛЬНА СТАТИСТИКА:");
            sb.AppendLine($"  Файлів із забороненими словами : {results.Count}");
            sb.AppendLine($"  Всього замін                   : {results.Sum(r => r.TotalReplacements):N0}");
            sb.AppendLine();

            sb.AppendLine("ТОП-10 ЗАБОРОНЕНИХ СЛІВ:");
            sb.AppendLine(new string('-', 40));
            var top10 = globalStats.OrderByDescending(x => x.Value).Take(10).ToList();
            for (int i = 0; i < top10.Count; i++)
                sb.AppendLine($"  {i + 1,2}. \"{top10[i].Key}\" — {top10[i].Value} разів");
            sb.AppendLine();

            sb.AppendLine("ЗНАЙДЕНІ ФАЙЛИ:");
            sb.AppendLine(new string('-', 40));
            foreach (var r in results.OrderByDescending(x => x.TotalReplacements))
            {
                sb.AppendLine();
                sb.AppendLine($"  Файл     : {r.FilePath}");
                sb.AppendLine($"  Розмір   : {FormatSize(r.FileSize)}");
                sb.AppendLine($"  Знайдено : {r.FoundAt:dd.MM.yyyy HH:mm:ss}");
                sb.AppendLine($"  Замін    : {r.TotalReplacements}");
                sb.AppendLine($"  Копія    : {r.CopiedPath}");
                sb.AppendLine($"  Редакція : {r.RedactPath}");
                sb.AppendLine("  Слова:");
                foreach (var kv in r.WordCounts.OrderByDescending(x => x.Value))
                    sb.AppendLine($"    - \"{kv.Key}\": {kv.Value}x");
            }

            sb.AppendLine();
            sb.AppendLine(sep);
            sb.AppendLine("КІНЕЦЬ ЗВІТУ");
            sb.AppendLine(sep);

            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            return path;
        }

        public static string FormatSize(long bytes)
        {
            if (bytes < 1024) return $"{bytes} Б";
            if (bytes < 1_048_576) return $"{bytes / 1024.0:F1} КБ";
            if (bytes < 1_073_741_824) return $"{bytes / 1_048_576.0:F1} МБ";
            return $"{bytes / 1_073_741_824.0:F2} ГБ";
        }
    }
}
