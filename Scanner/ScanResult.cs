using System;
using System.Collections.Generic;
using System.Linq;

namespace Scanner
{
    class ScanResult
    {
        public string FilePath { get; set; }
        public long FileSize { get; set; }
        public string CopiedPath { get; set; }
        public string RedactPath { get; set; }
        public DateTime FoundAt { get; set; } = DateTime.Now;

        public Dictionary<string, int> WordCounts { get; set; }
            = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public int TotalReplacements => WordCounts.Values.Sum();
    }
}
