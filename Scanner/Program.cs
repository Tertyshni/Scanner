using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Scanner
{
    class Program
    {
        private const string MutexName = "ForbiddenWordScanner_SingleInstance_2025";

        static int Main(string[] args)
        {
            
            bool createdNew;
            using var mutex = new Mutex(true, MutexName, out createdNew);
            if (!createdNew)
            {
                Console.Error.WriteLine("Програма вже запущена! Дозволяється лише один екземпляр.");
                return 1;
            }

            if (args.Length > 0 && (args[0] == "--cli" || args[0] == "-c"))
                return RunCli(args);

            return RunInteractive();
        }

        

        static int RunInteractive()
        {
            Console.OutputEncoding = Encoding.UTF8;

            Console.WriteLine("===================================");
            Console.WriteLine("  СКАНЕР ЗАБОРОНЕНИХ СЛІВ v1.0");
            Console.WriteLine("===================================");
            Console.WriteLine();

            var words = AskForbiddenWords();
            if (words.Count == 0)
            {
                Console.WriteLine("Список слів порожній. Вихід.");
                return 1;
            }

            string outputFolder = AskOutputFolder();

            var engine = new ScanEngine
            {
                ForbiddenWords = words,
                OutputFolder = outputFolder,
            };

            
            engine.OnLog += msg => Console.WriteLine(msg);
            engine.OnFileFound += result =>
                Console.WriteLine($"  >> Замін у файлі: {result.TotalReplacements}");

            var done = new ManualResetEventSlim(false);
            engine.OnCompleted += done.Set;
            engine.OnStopped += done.Set;

            Console.WriteLine();
            Console.WriteLine("Керування під час сканування:");
            Console.WriteLine("  P — пауза   R — відновити   S — зупинити");
            Console.WriteLine();

            var sw = Stopwatch.StartNew();
            engine.Start();

            
            using var progressTimer = new Timer(_ =>
            {
                Console.WriteLine($"  [ПРОГРЕС] {engine.FilesScanned:N0}/{engine.TotalFiles:N0} файлів" +
                                  $" | знайдено: {engine.FilesFound}" +
                                  $" | {sw.Elapsed:mm\\:ss}");
            }, null, 3000, 3000);

           
            while (!done.IsSet)
            {
                if (!Console.KeyAvailable) { Thread.Sleep(50); continue; }

                switch (Console.ReadKey(intercept: true).Key)
                {
                    case ConsoleKey.P: engine.Pause(); break;
                    case ConsoleKey.R: engine.Resume(); break;
                    case ConsoleKey.S: engine.Stop(); break;
                }
            }

            sw.Stop();
            progressTimer.Dispose();

            PrintSummary(engine, sw.Elapsed);

            Console.WriteLine();
            Console.WriteLine("Натисніть будь-яку клавішу для виходу...");
            Console.ReadKey(true);
            return 0;
        }

        

        static int RunCli(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;

            string wordsArg = GetArg(args, "--words");
            string outputArg = GetArg(args, "--output");

            if (string.IsNullOrEmpty(wordsArg) || string.IsNullOrEmpty(outputArg))
            {
                Console.Error.WriteLine("Використання:");
                Console.Error.WriteLine("  --cli --words <файл|сл1,сл2> --output <папка>");
                return 2;
            }

            var words = LoadWords(wordsArg);
            if (words.Count == 0) { Console.Error.WriteLine("Список слів порожній."); return 3; }

            Console.WriteLine($"Слів: {words.Count} | Папка: {outputArg}");

            var engine = new ScanEngine { ForbiddenWords = words, OutputFolder = outputArg };
            engine.OnLog += Console.WriteLine;

            var done = new ManualResetEventSlim(false);
            engine.OnCompleted += done.Set;
            engine.OnStopped += done.Set;

            var sw = Stopwatch.StartNew();
            engine.Start();
            done.Wait();
            sw.Stop();

            PrintSummary(engine, sw.Elapsed);
            return 0;
        }

        

        static void PrintSummary(ScanEngine engine, TimeSpan elapsed)
        {
            Console.WriteLine();
            Console.WriteLine("===================================");
            Console.WriteLine("  РЕЗУЛЬТАТИ");
            Console.WriteLine("===================================");
            Console.WriteLine($"  Відскановано   : {engine.FilesScanned:N0}");
            Console.WriteLine($"  Знайдено файлів: {engine.FilesFound}");
            Console.WriteLine($"  Всього замін   : {engine.Results.Sum(r => r.TotalReplacements):N0}");
            Console.WriteLine($"  Час роботи     : {elapsed:mm\\:ss}");
            Console.WriteLine($"  Папка          : {engine.OutputFolder}");

            var top10 = engine.GlobalStats.OrderByDescending(x => x.Value).Take(10).ToList();
            if (top10.Count > 0)
            {
                Console.WriteLine();
                Console.WriteLine("  ТОП-10 СЛІВ:");
                for (int i = 0; i < top10.Count; i++)
                    Console.WriteLine($"    {i + 1,2}. \"{top10[i].Key}\" — {top10[i].Value}x");
            }

            Console.WriteLine("===================================");
        }

        

        static List<string> AskForbiddenWords()
        {
            Console.WriteLine("Заборонені слова:");
            Console.WriteLine("  1 — ввести вручну (через кому)");
            Console.WriteLine("  2 — завантажити з файлу");
            Console.Write("Вибір: ");

            var choice = Console.ReadLine()?.Trim();
            List<string> words;

            if (choice == "2")
            {
                Console.Write("Шлях до файлу: ");
                words = LoadWords((Console.ReadLine() ?? "").Trim().Trim('"'));
            }
            else
            {
                Console.Write("Слова через кому: ");
                words = ParseCsv(Console.ReadLine() ?? "");
            }

            Console.WriteLine($"Завантажено слів: {words.Count}");
            return words;
        }

        static string AskOutputFolder()
        {
            string def = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "ScanResults");

            Console.Write($"Вихідна папка [Enter = {def}]: ");
            var input = (Console.ReadLine() ?? "").Trim().Trim('"');
            string folder = string.IsNullOrEmpty(input) ? def : input;
            Console.WriteLine($"Папка: {folder}");
            return folder;
        }


        static List<string> LoadWords(string source)
        {
            if (File.Exists(source))
                return File.ReadAllLines(source, Encoding.UTF8)
                    .Select(l => l.Trim())
                    .Where(l => l.Length > 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

            return ParseCsv(source);
        }

        static List<string> ParseCsv(string csv) =>
            csv.Split(',')
               .Select(w => w.Trim())
               .Where(w => w.Length > 0)
               .Distinct(StringComparer.OrdinalIgnoreCase)
               .ToList();

        static string GetArg(string[] args, string key)
        {
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i].Equals(key, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            return null;
        }
    }
}
