using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace WizFileUltra
{
    [DataContract]
    public class AppSettings
    {
        [DataMember] public string Language { get; set; } = "tr";

        private static readonly string AppDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WizFileUltra");

        private static readonly string SettingsFile = Path.Combine(AppDataDir, "settings.json");

        public static void ClearOldSessionData()
        {
            try
            {
                string cacheFile = Path.Combine(AppDataDir, "file_cache.dat");
                if (File.Exists(cacheFile)) File.Delete(cacheFile);

                string oldLog = Path.Combine(AppDataDir, "debug_log.txt");
                if (File.Exists(oldLog)) File.Delete(oldLog);
            }
            catch { }
        }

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
                        if (settings != null) return settings;
                    }
                }
            }
            catch { }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                if (!Directory.Exists(AppDataDir))
                {
                    Directory.CreateDirectory(AppDataDir);
                }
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
