using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using PomoCat.Core;

namespace PomoCat
{
    /// Everything the app remembers. Lives only on this PC, in %APPDATA%\PomoCat\settings.json.
    internal sealed class Settings
    {
        private readonly string file;
        private readonly Dictionary<string, object> values;

        public Settings(string folder)
        {
            file = Path.Combine(folder, "settings.json");
            try { values = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(file)); }
            catch (Exception) { } // missing or damaged: start with the defaults
            values = values ?? new Dictionary<string, object>();
        }

        private T Get<T>(string key, T fallback) => values.TryGetValue(key, out var v) && v is T t ? t : fallback;

        private void Set(string key, object value)
        {
            values[key] = value;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                // Written beside the old file and swapped in, so a crash can't leave half a file.
                File.WriteAllText(file + ".new", new JavaScriptSerializer().Serialize(values));
                if (File.Exists(file)) File.Replace(file + ".new", file, null); else File.Move(file + ".new", file);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } // still remembered until he quits
        }

        public Lengths Lengths
        {
            get => new Lengths(Get("focusMinutes", 25), Get("breakMinutes", 5), Get("longBreakMinutes", 15), Get("longBreaks", true));
            set
            {
                values["focusMinutes"] = value.Focus;
                values["breakMinutes"] = value.ShortBreak;
                values["longBreakMinutes"] = value.LongBreak;
                Set("longBreaks", value.LongBreaksOn);
            }
        }

        public int Finished { get => Get("finishedSessions", 0); set => Set("finishedSessions", value); }

        public DateTime? Day
        {
            get => DateTime.TryParseExact(Get("finishedDay", ""), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null;
            set => Set("finishedDay", value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        public Blocklist Blocklist
        {
            get => new Blocklist(values.TryGetValue("sites", out var v) && v is IEnumerable list && !(v is string) ? list.Cast<object>().Select(o => o as string) : Blocklist.Suggested);
            set => Set("sites", value.Lines);
        }

        /// null until it has been explained and answered.
        public bool? WatchesSites { get => values.TryGetValue("watchesSites", out var v) ? v as bool? : null; set => Set("watchesSites", value); }
        /// True once "Continue" was chosen, so the explanation isn't repeated.
        public bool Explained { get => Get("permissionExplained", false); set => Set("permissionExplained", value); }
        public bool BlocksSites { get => Get("blocksSites", false); set => Set("blocksSites", value); }
        public string Display { get => Get<string>("display", null); set => Set("display", value); }
        /// 0 small, 1 medium, 2 large.
        public int CatSize { get => Math.Min(2, Math.Max(0, Get("catSize", 1))); set => Set("catSize", value); }
        public bool CatHidden { get => Get("catHidden", false); set => Set("catHidden", value); }
    }
}
