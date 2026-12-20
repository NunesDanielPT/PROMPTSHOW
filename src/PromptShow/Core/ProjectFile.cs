using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace PromptShow.Core
{
    /// <summary>The .promptshow file: JSON with the FlowDocument (XAML) and the markers.</summary>
    public sealed class ProjectData
    {
        public string Format { get; set; } = "promptshow";
        public int Version { get; set; } = 1;
        public string App { get; set; } = "PROMPTSHOW · Daniel Nunes · ShowKit";
        public DateTime SavedAt { get; set; } = DateTime.Now;
        public string Document { get; set; } = "";
        public List<MarkerInfo> Markers { get; set; } = new();
        public string? OriginalPath { get; set; }
    }

    public static class ProjectFile
    {
        public const string Extension = ".promptshow";
        public const string Filter = "Guião PROMPTSHOW (*.promptshow)|*.promptshow";
        public const string ImportFilter = "Documentos (*.docx;*.rtf;*.txt;*.pdf)|*.docx;*.rtf;*.txt;*.pdf|Word (*.docx)|*.docx|RTF (*.rtf)|*.rtf|Texto (*.txt)|*.txt|PDF (*.pdf)|*.pdf";

        public static string AutosavePath => Path.Combine(SettingsStore.Folder, "autosave.promptshow");
        public static string LockPath => Path.Combine(SettingsStore.Folder, "session.lock");

        public static void Save(string path, ProjectData data)
        {
            data.SavedAt = DateTime.Now;
            FileUtil.WriteAllTextAtomic(path, JsonSerializer.Serialize(data, SettingsStore.JsonOptions));
        }

        public static ProjectData Load(string path)
        {
            var data = JsonSerializer.Deserialize<ProjectData>(File.ReadAllText(path), SettingsStore.JsonOptions)
                       ?? throw new InvalidDataException("Ficheiro vazio.");
            if (data.Format != "promptshow") throw new InvalidDataException("Não é um ficheiro PROMPTSHOW.");
            data.Markers ??= new();
            return data;
        }
    }
}
