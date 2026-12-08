using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace WizFileUltra
{
    [DataContract]
    public class AppSettings
    {
        [DataMember] public string Language { get; set; } = "tr";
        [DataMember] public string SearchText { get; set; } = "";
        [DataMember] public string CustomExtensions { get; set; } = "";
        [DataMember] public string SelectedDrive { get; set; } = "";
        [DataMember] public string SelectedFolder { get; set; } = "";
        [DataMember] public List<string> SearchHistory { get; set; } = new List<string>();

        private static readonly string AppDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WizFileUltra");

        private static readonly string SettingsFile = Path.Combine(AppDataDir, "settings.json");

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsFile))
                {
                    using (var fs = File.OpenRead(SettingsFile))
                    {
                        var ser = new DataContractJsonSerializer(typeof(AppSettings));
                        var settings = (AppSettings)ser.ReadObject(fs);
                        if (settings != null)
                        {
                            if (settings.SearchHistory == null)
                                settings.SearchHistory = new List<string>();
                            return settings;
                        }
                    }
                }
            }
            catch { }
            return new AppSettings();
        }

        public void AddSearchHistory(string query, int maxItems = 15)
        {
            if (string.IsNullOrWhiteSpace(query)) return;
            string clean = query.Trim();
            if (SearchHistory == null) SearchHistory = new List<string>();

            for (int i = SearchHistory.Count - 1; i >= 0; i--)
            {
                if (string.Equals(SearchHistory[i], clean, StringComparison.OrdinalIgnoreCase))
                {
                    SearchHistory.RemoveAt(i);
                }
            }

            SearchHistory.Insert(0, clean);
            if (SearchHistory.Count > maxItems)
            {
                SearchHistory.RemoveRange(maxItems, SearchHistory.Count - maxItems);
            }
        }

        public void Save()
        {
            try
            {
                if (!Directory.Exists(AppDataDir))
                {
                    Directory.CreateDirectory(AppDataDir);
                }
                if (SearchHistory == null) SearchHistory = new List<string>();
                using (var fs = File.Create(SettingsFile))
                {
                    var ser = new DataContractJsonSerializer(typeof(AppSettings));
                    ser.WriteObject(fs, this);
                }
            }
            catch { }
        }
    }
}
