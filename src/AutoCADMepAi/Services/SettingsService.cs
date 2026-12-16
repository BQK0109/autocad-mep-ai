using System;
using System.IO;
using AutoCADMepAi.Models;
using Newtonsoft.Json;

namespace AutoCADMepAi.Services
{
    public static class SettingsService
    {
        private static readonly string AppDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AutoCADMepAi");

        private static readonly string SettingsPath = Path.Combine(AppDataDir, "settings.json");

        public static AppSettings Load()
        {
            try
            {
                if (!File.Exists(SettingsPath))
                {
                    return new AppSettings();
                }

                var json = File.ReadAllText(SettingsPath);
                return JsonConvert.DeserializeObject<AppSettings>(json) ?? new AppSettings();
            }
            catch
            {
                return new AppSettings();
            }
        }

        public static void Save(AppSettings settings)
        {
            Directory.CreateDirectory(AppDataDir);
            var json = JsonConvert.SerializeObject(settings, Formatting.Indented);
            File.WriteAllText(SettingsPath, json);
        }

        public static string GetExportDirectory()
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "AutoCAD-MEP-AI-Exports");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }
}
