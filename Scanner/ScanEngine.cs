using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Scanner;

namespace Scanner
{
    class ScanEngine
    {
        public List<string> ForbiddenWords { get; set; } = new List<string>();
        public string OutputFolder { get; set; }

        public List<ScanResult> Results { get; } = new List<ScanResult>();
        public ConcurrentDictionary<string, int> GlobalStats { get; }
            = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public int FilesScanned => _filesScanned;
        public int TotalFiles => _totalFiles;
        public int FilesFound => _filesFound;
        public string CurrentFile { get; private set; } = "";
        public string CurrentDrive { get; private set; } = "";

        private int _filesScanned, _totalFiles, _filesFound;

        public bool IsRunning { get; private set; }
        public bool IsPaused { get; private set; }


        private CancellationTokenSource _cts;


        private readonly ManualResetEventSlim _pauseGate = new ManualResetEventSlim(true);

        private readonly object _resultsLock = new object();


        public event Action<string> OnLog;
        public event Action<ScanResult> OnFileFound;
        public event Action OnCompleted;
        public event Action OnStopped;

        private static readonly HashSet<string> TextExtensions =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                ".txt", ".log", ".csv", ".xml", ".json", ".html", ".htm",
                ".md",  ".ini", ".cfg", ".config", ".bat",  ".ps1",
                ".cs",  ".java",".py",  ".js",    ".ts",   ".css",
                ".sql", ".yaml",".yml", ".toml",  ".rtf",  ".c", ".h",
            };

      

        public void Start()
        {
            if (IsRunning) return;

            _cts = new CancellationTokenSource();
            _pauseGate.Set();
            IsRunning = true;
            IsPaused = false;

            Results.Clear();
            GlobalStats.Clear();
            _filesScanned = _totalFiles = _filesFound = 0;

            Task.Run(() => RunScan(_cts.Token));
        }

        public void Pause()
        {
            if (!IsRunning || IsPaused) return;
            _pauseGate.Reset();   
            IsPaused = true;
            OnLog?.Invoke("[ПАУЗА] Призупинено.");
        }

        public void Resume()
        {
            if (!IsRunning || !IsPaused) return;
            _pauseGate.Set();     
            IsPaused = false;
            OnLog?.Invoke("[ВІДНОВЛЕННЯ] Продовжуємо...");
        }

        public void Stop()
        {
            if (!IsRunning) return;
            _cts?.Cancel();
            _pauseGate.Set();     
            IsRunning = false;
            IsPaused = false;
            OnLog?.Invoke("[ЗУПИНКА] Зупинено.");
            OnStopped?.Invoke();
        }

        

        private void RunScan(CancellationToken token)
        {
            try
            {
                var drives = DriveInfo.GetDrives()
                    .Where(d => d.IsReady &&
                        (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable))
                    .ToList();

                OnLog?.Invoke($"[СТАРТ] Накопичувачів: {drives.Count}");

                
                OnLog?.Invoke("[INFO] Підрахунок файлів...");
                foreach (var drive in drives)
                    CountFiles(drive.RootDirectory, token);
                OnLog?.Invoke($"[INFO] Всього файлів: {_totalFiles:N0}");

                Directory.CreateDirectory(Path.Combine(OutputFolder, "originals"));
                Directory.CreateDirectory(Path.Combine(OutputFolder, "redacted"));

                
                foreach (var drive in drives)
                {
                    if (token.IsCancellationRequested) break;
                    CurrentDrive = drive.Name;
                    OnLog?.Invoke($"[ДИСК] {drive.Name}");
                    ScanDirectory(drive.RootDirectory, token);
                }

                if (!token.IsCancellationRequested)
                {
                    string report = ReportGenerator.Generate(
                        Results, new Dictionary<string, int>(GlobalStats), OutputFolder);
                    OnLog?.Invoke($"[ЗВІТ] {report}");
                    OnLog?.Invoke($"[ГОТОВО] Знайдено файлів: {_filesFound}");
                    IsRunning = false;
                    OnCompleted?.Invoke();
                }
            }
            catch (OperationCanceledException) { IsRunning = false; }
            catch (Exception ex)
            {
                OnLog?.Invoke($"[ПОМИЛКА] {ex.Message}");
                IsRunning = false;
                OnCompleted?.Invoke();
            }
        }

        private void CountFiles(DirectoryInfo dir, CancellationToken token)
        {
            if (token.IsCancellationRequested) return;
            try
            {
                int count = dir.EnumerateFiles()
                    .Count(f => TextExtensions.Contains(f.Extension));
                Interlocked.Add(ref _totalFiles, count);

                foreach (var sub in dir.EnumerateDirectories())
                {
                    if (token.IsCancellationRequested) break;
                    CountFiles(sub, token);
                }
            }
            catch { }
        }

        private void ScanDirectory(DirectoryInfo dir, CancellationToken token)
        {
            if (token.IsCancellationRequested) return;

         
            _pauseGate.Wait(token);
            if (token.IsCancellationRequested) return;

            try
            {
                var files = dir.EnumerateFiles()
                    .Where(f => TextExtensions.Contains(f.Extension))
                    .ToList();

                
                var opts = new ParallelOptions
                {
                    MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1),
                    CancellationToken = token,
                };

                Parallel.ForEach(files, opts, file =>
                {
                    _pauseGate.Wait(token);
                    if (!token.IsCancellationRequested)
                        ScanFile(file);
                });

                foreach (var sub in dir.EnumerateDirectories())
                {
                    if (token.IsCancellationRequested) break;
                    ScanDirectory(sub, token);
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }

        private void ScanFile(FileInfo file)
        {
            if (file.Length > 52_428_800)   
            {
                Interlocked.Increment(ref _filesScanned);
                return;
            }

            string content = TryRead(file.FullName);
            if (content == null)
            {
                Interlocked.Increment(ref _filesScanned);
                return;
            }

            var found = FindWords(content);
            CurrentFile = file.Name;
            Interlocked.Increment(ref _filesScanned);

            if (found.Count == 0) return;

            foreach (var kv in found)
                GlobalStats.AddOrUpdate(kv.Key, kv.Value, (_, old) => old + kv.Value);

            try { FileProcessor.CopyOriginal(file.FullName, OutputFolder); } catch { }

            string redactPath = "";
            try
            {
                redactPath = FileProcessor.WriteRedacted(
                    file.FullName, content, found.Keys, OutputFolder);
            }
            catch { }

            var result = new ScanResult
            {
                FilePath = file.FullName,
                FileSize = file.Length,
                WordCounts = found,
                CopiedPath = FileProcessor.GetDestPath(file.FullName, OutputFolder, "originals"),
                RedactPath = redactPath,
            };

            lock (_resultsLock)
            {
                Results.Add(result);
                _filesFound = Results.Count;
            }

            OnFileFound?.Invoke(result);
            OnLog?.Invoke($"[ЗНАЙДЕНО] {file.FullName} ({found.Values.Sum()} замін)");
        }

        private Dictionary<string, int> FindWords(string content)
        {
            var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var word in ForbiddenWords)
            {
                if (string.IsNullOrWhiteSpace(word)) continue;
                int count = Regex.Matches(content, Regex.Escape(word),
                    RegexOptions.IgnoreCase).Count;
                if (count > 0)
                    result[word] = count;
            }
            return result;
        }

        private static string TryRead(string path)
        {
            try { return File.ReadAllText(path, Encoding.UTF8); }
            catch
            {
                try { return File.ReadAllText(path, Encoding.Default); }
                catch { return null; }
            }
        }
    }
}
