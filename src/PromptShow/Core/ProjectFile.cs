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
        public static string Filter => Loc.L("Guião PROMPTSHOW (*.promptshow)|*.promptshow", "PROMPTSHOW script (*.promptshow)|*.promptshow");
        public static string ImportFilter => Loc.L("Documentos (*.docx;*.rtf;*.txt;*.pdf)|*.docx;*.rtf;*.txt;*.pdf|Word (*.docx)|*.docx|RTF (*.rtf)|*.rtf|Texto (*.txt)|*.txt|PDF (*.pdf)|*.pdf", "Documents (*.docx;*.rtf;*.txt;*.pdf)|*.docx;*.rtf;*.txt;*.pdf|Word (*.docx)|*.docx|RTF (*.rtf)|*.rtf|Text (*.txt)|*.txt|PDF (*.pdf)|*.pdf");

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
                       ?? throw new InvalidDataException(Loc.L("Ficheiro vazio.", "Empty file."));
            if (data.Format != "promptshow") throw new InvalidDataException(Loc.L("Não é um ficheiro PROMPTSHOW.", "Not a PROMPTSHOW file."));
            data.Markers ??= new();
            return data;
        }
    }
}
