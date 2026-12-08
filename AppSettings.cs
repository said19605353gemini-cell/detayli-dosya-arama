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
        [DataMember] public string SearchText { get; set; } = "";
        [DataMember] public string CustomExtensions { get; set; } = "";
        [DataMember] public string SelectedDrive { get; set; } = "";
        [DataMember] public string SelectedFolder { get; set; } = "";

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
