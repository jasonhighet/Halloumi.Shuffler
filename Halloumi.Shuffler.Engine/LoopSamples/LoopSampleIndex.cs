using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Halloumi.Shuffler.AudioLibrary.LoopSamples
{
    /// <summary>Which keys a loop search allows (CastingCouch's key scopes, docs/loop-stems.md "Filters").</summary>
    public enum LoopKeyScope
    {
        /// <summary>Loops marked with the track's mode only ("D min").</summary>
        SameMode,

        /// <summary>The track's mode, plus loops with a root but no mode ("D min + D").</summary>
        SameModeAndUnmarked,

        /// <summary>Any mode with a matching root ("D min + D + D maj").</summary>
        AnyMode,

        /// <summary>Loops with no key: drums, breaks, percussion.</summary>
        Atonal
    }

    /// <summary>What to search the loop library for.</summary>
    public sealed class LoopSampleQuery
    {
        /// <summary>Words to find in the file name, folder or genre.</summary>
        public string Text { get; set; } = "";

        /// <summary>A genre folder, or empty for all.</summary>
        public string Genre { get; set; } = "";

        /// <summary>The track's root (0 = C ... 11 = B), or -1 when the track has no key.</summary>
        public int TrackRoot { get; set; } = -1;

        public bool TrackMinor { get; set; }

        public LoopKeyScope KeyScope { get; set; } = LoopKeyScope.SameModeAndUnmarked;

        /// <summary>How far a loop's root can be from the track's, in semitones (0–6).</summary>
        public int KeyTolerance { get; set; } = 2;

        /// <summary>The track's tempo here, or 0 for no tempo filter.</summary>
        public double TrackBpm { get; set; }

        /// <summary>The tempo window, ± this percent of the track's tempo.</summary>
        public double BpmTolerancePercent { get; set; } = 30;

        /// <summary>Also loops at half or double the track's tempo.</summary>
        public bool HalfAndDoubleTime { get; set; }

        /// <summary>The most results to return.</summary>
        public int Limit { get; set; } = 2000;
    }

    /// <summary>A loop from CastingCouch's library, as found by a search.</summary>
    public sealed class LoopSample
    {
        public string FilePath { get; set; }

        public string FileName { get; set; }

        public string Folder { get; set; }

        public string Genre { get; set; }

        /// <summary>0 = C ... 11 = B, or null when the loop has no key.</summary>
        public int? Root { get; set; }

        /// <summary>"major", "minor", or null when not marked.</summary>
        public string Mode { get; set; }

        /// <summary>The loop's own tempo, if known.</summary>
        public double? Bpm { get; set; }

        /// <summary>
        ///     The loop's tempo as it lines up with the track's: its BPM, halved or doubled when it was found at half
        ///     or double time. What it's rendered at.
        /// </summary>
        public double? MatchBpm { get; set; }

        public double DurationSeconds { get; set; }

        /// <summary>Where the BPM came from: ASD, HEADER, REGEX, INFERRED or UNKNOWN.</summary>
        public string BpmSource { get; set; }

        /// <summary>The semitones it's moved to be in the track's key (0 when atonal or there's no key filter).</summary>
        public int Transpose { get; set; }

        /// <summary>Its length in bars at <see cref="MatchBpm" />: one of <see cref="LoopSampleIndex.BarCounts" />. 0 if its tempo isn't known.</summary>
        public int Bars { get; set; }

        /// <summary>"D min", "D", "D maj", or "" for an atonal loop.</summary>
        public string KeyText
        {
            get
            {
                if (!Root.HasValue) return "";
                var name = LoopSampleIndex.RootNames[Root.Value];
                if (Mode == "minor") return name + " min";
                if (Mode == "major") return name + " maj";
                return name;
            }
        }
    }

    /// <summary>
    ///     CastingCouch's sample library (docs/loop-stems.md, "The sample library: CastingCouch's"), read-only.
    ///     CastingCouch scans and indexes; Shuffler only searches. The filters and the sort are CastingCouch's, so
    ///     the two find the same loops.
    /// </summary>
    public static class LoopSampleIndex
    {
        public static readonly string[] RootNames = { "C", "C#", "D", "Eb", "E", "F", "F#", "G", "Ab", "A", "Bb", "B" };

        public static readonly int[] BarCounts = { 1, 2, 3, 4, 6, 8, 12, 16, 24, 32 };

        /// <summary>CastingCouch's database.</summary>
        public static string DatabasePath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CastingCouch",
                "CastingCouchLibrary.db");

        public static bool IsAvailable => File.Exists(DatabasePath);

        private static string ConnectionString => $"Data Source={DatabasePath};Version=3;Read Only=True;";

        /// <summary>The genre folders that have loops, most loops first.</summary>
        public static List<string> GetGenres()
        {
            var genres = new List<string>();
            if (!IsAvailable) return genres;

            using (var connection = Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT genre_folder FROM samples WHERE sample_type = 'loop' AND genre_folder <> '' " +
                                      "GROUP BY genre_folder ORDER BY COUNT(*) DESC";
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read()) genres.Add(reader.GetString(0));
                }
            }
            return genres;
        }

        /// <summary>
        ///     The loops that match, sorted as CastingCouch sorts them: loops with a key first, then the smallest
        ///     transpose, then the nearest tempo, then by name.
        /// </summary>
        public static List<LoopSample> Search(LoopSampleQuery query)
        {
            var results = new List<LoopSample>();
            if (!IsAvailable) return results;

            using (var connection = Open())
            {
                var fts = FtsExpression(query.Text);
                try
                {
                    results = Run(connection, query, fts, false);
                }
                catch (SQLiteException) when (fts != null)
                {
                    // no FTS5 in this SQLite: search the names with LIKE instead
                    results = Run(connection, query, fts, true);
                }
            }

            foreach (var sample in results) Describe(sample, query);
            results = results.Where(x => x.Bars > 0 || !x.MatchBpm.HasValue).ToList();

            results.Sort((a, b) =>
            {
                if (a.Root.HasValue != b.Root.HasValue) return a.Root.HasValue ? -1 : 1;
                var transpose = Math.Abs(a.Transpose).CompareTo(Math.Abs(b.Transpose));
                if (transpose != 0) return transpose;
                if (a.MatchBpm.HasValue && b.MatchBpm.HasValue && query.TrackBpm > 0)
                {
                    var difference = Math.Abs(a.MatchBpm.Value - query.TrackBpm) - Math.Abs(b.MatchBpm.Value - query.TrackBpm);
                    if (Math.Abs(difference) > 0.5) return difference < 0 ? -1 : 1;
                }
                return string.Compare(a.FileName, b.FileName, StringComparison.OrdinalIgnoreCase);
            });

            return results.Count > query.Limit ? results.GetRange(0, query.Limit) : results;
        }

        /// <summary>
        ///     A library track's key ("Dm", "Eb", as <c>KeyHelper.ParseKey</c> gives it) as a root and mode. False if
        ///     it hasn't got one.
        /// </summary>
        public static bool ParseTrackKey(string key, out int root, out bool minor)
        {
            root = -1;
            minor = false;
            if (string.IsNullOrWhiteSpace(key)) return false;

            key = key.Trim();
            int letter;
            switch (char.ToUpperInvariant(key[0]))
            {
                case 'C': letter = 0; break;
                case 'D': letter = 2; break;
                case 'E': letter = 4; break;
                case 'F': letter = 5; break;
                case 'G': letter = 7; break;
                case 'A': letter = 9; break;
                case 'B': letter = 11; break;
                default: return false;
            }

            var rest = key.Substring(1);
            if (rest.StartsWith("b")) letter += 11;
            else if (rest.StartsWith("#")) letter += 1;

            root = letter % 12;
            minor = rest.EndsWith("m") || rest.IndexOf("min", StringComparison.OrdinalIgnoreCase) >= 0;
            return true;
        }

        /// <summary>The semitones from a loop's root to the track's, the shortest way round (−6 to +5).</summary>
        public static int ShortestShift(int trackRoot, int loopRoot)
        {
            var delta = ((trackRoot - loopRoot) % 12 + 12) % 12;
            return delta > 5 ? delta - 12 : delta;
        }

        private static SQLiteConnection Open()
        {
            var connection = new SQLiteConnection(ConnectionString);
            connection.Open();
            return connection;
        }

        private static List<LoopSample> Run(SQLiteConnection connection, LoopSampleQuery query, string fts, bool like)
        {
            var sql = new StringBuilder(
                "SELECT s.file_path, s.file_name, s.parent_folder, s.genre_folder, s.root_pitch_class, s.mode, s.bpm, " +
                "s.duration_sec, s.metadata_source ");
            sql.Append(fts != null && !like ? "FROM sample_fts f CROSS JOIN samples s ON s.id = f.rowid " : "FROM samples s ");

            var where = new List<string> { "s.sample_type = 'loop'" };
            var parameters = new List<SQLiteParameter>();

            if (fts != null && !like)
            {
                where.Add("sample_fts MATCH @fts");
                parameters.Add(new SQLiteParameter("@fts", fts));
            }
            else if (fts != null)
            {
                var words = Words(query.Text);
                for (var i = 0; i < words.Count; i++)
                {
                    where.Add($"(s.file_name LIKE @w{i} OR s.parent_folder LIKE @w{i})");
                    parameters.Add(new SQLiteParameter("@w" + i, "%" + words[i] + "%"));
                }
            }

            if (!string.IsNullOrEmpty(query.Genre))
            {
                where.Add("s.genre_folder = @genre");
                parameters.Add(new SQLiteParameter("@genre", query.Genre));
            }

            if (query.KeyScope == LoopKeyScope.Atonal)
            {
                where.Add("s.root_pitch_class IS NULL");
            }
            else if (query.TrackRoot >= 0)
            {
                var tolerance = Math.Max(0, Math.Min(6, query.KeyTolerance));
                var roots = Enumerable.Range(0, 12).Where(x => Math.Abs(ShortestShift(query.TrackRoot, x)) <= tolerance);
                where.Add("s.root_pitch_class IN (" + string.Join(",", roots) + ")");

                var mode = query.TrackMinor ? "'minor'" : "'major'";
                if (query.KeyScope == LoopKeyScope.SameMode) where.Add("s.mode = " + mode);
                else if (query.KeyScope == LoopKeyScope.SameModeAndUnmarked) where.Add("(s.mode = " + mode + " OR s.mode IS NULL)");
            }

            if (query.TrackBpm > 0)
            {
                var windows = new List<double> { 1 };
                if (query.HalfAndDoubleTime)
                {
                    windows.Add(0.5);
                    windows.Add(2);
                }
                where.Add("(" + string.Join(" OR ", windows.Select(x => BpmWindow(query, x))) + ")");
            }

            sql.Append("WHERE " + string.Join(" AND ", where) + " LIMIT 25000");

            var results = new List<LoopSample>();
            using (var command = connection.CreateCommand())
            {
                command.CommandText = sql.ToString();
                command.Parameters.AddRange(parameters.ToArray());
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        results.Add(new LoopSample
                        {
                            FilePath = reader.GetString(0),
                            FileName = reader.GetString(1),
                            Folder = reader.IsDBNull(2) ? "" : reader.GetString(2),
                            Genre = reader.IsDBNull(3) ? "" : reader.GetString(3),
                            Root = reader.IsDBNull(4) ? (int?) null : Convert.ToInt32(reader.GetValue(4)),
                            Mode = reader.IsDBNull(5) ? null : reader.GetString(5),
                            Bpm = reader.IsDBNull(6) ? (double?) null : Convert.ToDouble(reader.GetValue(6)),
                            DurationSeconds = reader.IsDBNull(7) ? 0 : Convert.ToDouble(reader.GetValue(7)),
                            BpmSource = reader.IsDBNull(8) ? "" : reader.GetString(8)
                        });
                    }
                }
            }
            return results;
        }

        private static string BpmWindow(LoopSampleQuery query, double factor)
        {
            var target = query.TrackBpm / factor; // a loop at double time is found at twice the tempo
            var delta = target * query.BpmTolerancePercent / 100;
            return "s.bpm BETWEEN " + (target - delta).ToString("0.000", CultureInfo.InvariantCulture) + " AND " +
                   (target + delta).ToString("0.000", CultureInfo.InvariantCulture);
        }

        /// <summary>Fills in the transpose, the tempo it lines up at, and its bars.</summary>
        private static void Describe(LoopSample sample, LoopSampleQuery query)
        {
            sample.Transpose = query.KeyScope != LoopKeyScope.Atonal && query.TrackRoot >= 0 && sample.Root.HasValue
                ? ShortestShift(query.TrackRoot, sample.Root.Value)
                : 0;

            if (!sample.Bpm.HasValue || sample.Bpm.Value <= 20)
            {
                sample.MatchBpm = null;
                sample.Bars = 0;
                return;
            }

            // at half or double time, the loop lines up at half or double its own tempo
            var bpm = sample.Bpm.Value;
            if (query.TrackBpm > 0)
            {
                var best = bpm;
                foreach (var factor in new[] { 0.5, 2.0 })
                {
                    if (!query.HalfAndDoubleTime) break;
                    if (Math.Abs(Math.Log(bpm * factor / query.TrackBpm)) < Math.Abs(Math.Log(best / query.TrackBpm)))
                        best = bpm * factor;
                }
                bpm = best;
            }
            sample.MatchBpm = bpm;

            // the nearest usual bar count (a 4.2-bar file has a tail)
            var bars = sample.DurationSeconds * bpm / 240;
            if (bars < 0.75)
            {
                sample.Bars = 0; // less than a bar at this tempo: can't be laid over the track's bars
                return;
            }
            sample.Bars = BarCounts.OrderBy(x => Math.Abs(Math.Log(bars / x))).First();
        }

        /// <summary>"word"* for each word (all must match), or null when there are no words.</summary>
        private static string FtsExpression(string text)
        {
            var words = Words(text);
            return words.Count == 0 ? null : string.Join(" ", words.Select(x => "\"" + x + "\"*"));
        }

        private static List<string> Words(string text)
        {
            var words = new List<string>();
            var current = new StringBuilder();
            foreach (var c in (text ?? "") + " ")
            {
                if (char.IsLetterOrDigit(c))
                {
                    current.Append(c);
                }
                else if (current.Length > 0)
                {
                    words.Add(current.ToString());
                    current.Clear();
                }
            }
            return words;
        }
    }
}
