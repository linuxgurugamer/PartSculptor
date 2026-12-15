using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using ClickThroughFix;
using UnityEngine;

namespace PartSculptor
{
    // Restore encoded welded part titles after loading.
    [KSPAddon(KSPAddon.Startup.MainMenu, false)]
    internal sealed class WeldedDescriptionLinks : MonoBehaviour
    {
        void Start()
        {
            foreach (AvailablePart part in PartLoader.LoadedPartsList)
            {
                if (part == null || part.partPrefab == null || part.partPrefab.Modules == null) continue;
                Welded marker = part.partPrefab.FindModuleImplementing<Welded>();
                if (marker == null) continue;
                part.title = MorphedPartExporter.DecodeWeldTitle(part.title, marker.encodedPartTitle);
                part.description = MorphedPartExporter.RestoreWeldDescription(part.description);
            }
        }
    }

    // Independent editor host: managing exports does not require a vessel or a PAW.
    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    internal sealed class WeldedPartsWindow : MonoBehaviour
    {
        const int WindowId = 0x51434A;
        static bool openRequested;
        bool visible, refreshRequested;
        Rect window = new Rect(220, 180, 640, 440);
        Vector2 scroll;
        string status = "";
        bool failed;
        Entry pendingDelete;
        readonly List<Entry> entries = new List<Entry>();
        sealed class Entry
        {
            internal string Folder, Name, Title, Root, Location;
        }
        internal static void Open() { openRequested = true; }
        static bool IsLink(string path)
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        static void CheckRoot(string root)
        {
            // Never traverse a redirected export directory or its GameData parents.
            for (DirectoryInfo dir = new DirectoryInfo(root); dir != null && dir.Exists; dir = dir.Parent)
                if (IsLink(dir.FullName)) throw new IOException("Linked export locations are not supported for deletion: " + dir.FullName);
        }
        static Entry ReadEntry(string root, string folder)
        {
            folder = Path.GetFullPath(folder);
            if (!string.Equals(Path.GetDirectoryName(folder), root, StringComparison.Ordinal) ||
                IsLink(folder)) return null;
            string name = Path.GetFileName(folder);
            if (MorphedPartExporter.NameError(name) != null) return null;
            string cfgPath = Path.Combine(folder, "part.cfg"), modelPath = Path.Combine(folder, "model.mu");
            if (!File.Exists(cfgPath) || !File.Exists(modelPath) || IsLink(cfgPath) || IsLink(modelPath)) return null;
            ConfigNode rootNode = ConfigNode.Parse(File.ReadAllText(cfgPath));
            if (rootNode == null) return null;
            ConfigNode cfg;
            if (rootNode.name == "PART") cfg = rootNode;
            else
            {
                ConfigNode[] parts = rootNode.GetNodes("PART");
                if (parts.Length != 1 || rootNode.nodes.Count != 1 || rootNode.values.Count != 0) return null;
                cfg = parts[0];
            }
            if (cfg.GetValue("name") != name) return null;
            bool welded = false;
            string encodedTitle = null;
            foreach (ConfigNode module in cfg.GetNodes("MODULE"))
                if (module.GetValue("name") == "Welded")
                {
                    welded = true;
                    encodedTitle = module.GetValue(MorphedPartExporter.WeldTitleEncodedKey);
                }
            ConfigNode[] models = cfg.GetNodes("MODEL");
            if (!welded || models.Length != 1 || models[0].GetValue("model") != MorphedPartExporter.WeldExportUrl(name, folder) + "/model") return null;
            return new Entry { Folder = folder, Name = name, Root = root, Location = Path.GetFileName(root), Title = MorphedPartExporter.DecodeWeldTitle(MorphedPartExporter.ResolveExportLocalization(folder, cfg.GetValue("title") ?? name), encodedTitle) };
        }
        static void CheckTree(string directory)
        {
            if (IsLink(directory)) throw new IOException("Cannot delete a linked folder: " + directory);
            foreach (string file in Directory.GetFiles(directory))
                if (IsLink(file)) throw new IOException("Cannot delete an export containing linked files: " + file);
            foreach (string child in Directory.GetDirectories(directory)) CheckTree(child);
        }
        void Refresh()
        {
            entries.Clear();
            try
            {
                int skipped = 0;
                foreach (string directory in MorphedPartExporter.WeldExportDirectories())
                {
                    string root = MorphedPartExporter.WeldExportPath(directory);
                    if (!Directory.Exists(root)) continue;
                    try
                    {
                        CheckRoot(root);
                        foreach (string folder in Directory.GetDirectories(root))
                        {
                            try { Entry entry = ReadEntry(root, folder); if (entry != null) entries.Add(entry); }
                            catch (Exception) { ++skipped; }
                        }
                    }
                    catch (Exception) { ++skipped; }
                }
                entries.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
                if (skipped != 0 && !failed) status = "Could not inspect " + skipped + " export folder(s).";
            }
            catch (Exception ex) { failed = true; status = "Cannot list welded parts: " + ex.Message; }
        }
        void Delete(Entry entry)
        {
            try
            {
                string root = entry.Root;
                // Revalidate against the fixed list of supported roots before deleting.
                if (!Array.Exists(MorphedPartExporter.WeldExportDirectories(), d => string.Equals(MorphedPartExporter.WeldExportPath(d), root, StringComparison.Ordinal)))
                    throw new IOException("Unsupported weld directory.");
                CheckRoot(root);
                Entry current = ReadEntry(root, entry.Folder);
                if (current == null || current.Name != entry.Name) throw new IOException("The export is no longer a verified welded part.");
                CheckTree(current.Folder);
                Directory.Delete(current.Folder, true);
                failed = false;
                status = "Deleted " + current.Name + ". Restart KSP to remove the loaded part from the editor.";
            }
            catch (Exception ex) { failed = true; status = "Could not delete " + entry.Name + ": " + ex.Message; }
            pendingDelete = null;
            refreshRequested = true;
        }
        void OnDestroy() { openRequested = false; }
        void OnGUI()
        {
            if (!HighLogic.LoadedSceneIsEditor) return;
            if (Event.current.type == EventType.Layout)
            {
                if (openRequested) { openRequested = false; visible = true; refreshRequested = true; pendingDelete = null; status = ""; failed = false; }
                if (refreshRequested) { refreshRequested = false; Refresh(); }
            }
            if (!visible) return;
            window.width = Mathf.Min(640f, Mathf.Max(1f, Screen.width - 16f));
            window.height = Mathf.Min(440f, Mathf.Max(1f, Screen.height - 16f));
            window.x = Mathf.Clamp(window.x, 8f, Mathf.Max(8f, Screen.width - window.width - 8f));
            window.y = Mathf.Clamp(window.y, 8f, Mathf.Max(8f, Screen.height - window.height - 8f));
            GUISkin old = GUI.skin;
            try
            {
                GUI.skin = ScaleUserSettings.WindowSkin(old);
                window = ClickThruBlocker.GUIWindow(WindowId, window, Draw, "PartSculptor - Manage welded parts");
            }
            finally { GUI.skin = old; }
        }
        void Draw(int id)
        {
            GUIStyle wrap = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = false };
            GUIStyle warning = new GUIStyle(wrap) { fontStyle = FontStyle.Bold };
            warning.normal.textColor = new Color(1f, .75f, .05f, 1f);
            float width = window.width - 24f;
            GUI.Label(new Rect(12, 26, width, 42), "Welded exports: VAB, SPH and legacy Exports (" + entries.Count + ")", wrap);
            GUILayout.BeginArea(new Rect(12, 68, width, Mathf.Max(1, window.height - 230)));
            scroll = GUILayout.BeginScrollView(scroll);
            if (entries.Count == 0) GUILayout.Label("No verified welded parts found.", wrap);
            foreach (Entry entry in entries)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(entry.Title + "\n" + entry.Name + " [" + entry.Location + "]", wrap, GUILayout.ExpandWidth(true));
                bool previous = GUI.enabled;
                GUI.enabled = previous && pendingDelete == null;
                if (GUILayout.Button("Delete...", GUILayout.Width(90f))) pendingDelete = entry;
                GUI.enabled = previous;
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            float footer = window.height - 155f;
            GUI.Label(new Rect(12, footer, width, 72), pendingDelete == null ?
                "Deleting removes files from disk, not the currently loaded part. Restart KSP afterward. Existing craft or saves using deleted parts may fail to load." :
                "Permanently delete " + pendingDelete.Name + " and all files in its export folder? Existing craft or saves using this part may fail to load.", warning);
            GUIStyle result = new GUIStyle(wrap);
            if (failed) { result.normal.textColor = Color.red; result.fontStyle = FontStyle.Bold; }
            GUI.Label(new Rect(12, footer + 72, width, 42), status, result);
            float buttonWidth = (width - 12f) / 2f;
            if (GUI.Button(new Rect(12, window.height - 36, buttonWidth, 28), pendingDelete == null ? "Refresh" : "Confirm delete"))
            {
                if (pendingDelete == null) { status = ""; failed = false; refreshRequested = true; }
                else Delete(pendingDelete);
            }
            if (GUI.Button(new Rect(24 + buttonWidth, window.height - 36, buttonWidth, 28), pendingDelete == null ? "Close" : "Cancel") | WindowCloseButton.Draw(window))
            {
                if (pendingDelete != null) pendingDelete = null;
                else visible = false;
            }
            GUI.DragWindow(new Rect(0, 0, window.width, 26));
        }

        // Start a small OS helper that waits for the current game to exit before
        // relaunching the same executable. No second KSP instance writes saves/logs concurrently.
        internal static void RestartGame()
        {
            using (Process current = Process.GetCurrentProcess())
            {
                string executable = current.MainModule.FileName;
                if (string.IsNullOrEmpty(executable) || !File.Exists(executable))
                    throw new IOException("Cannot locate the current KSP executable.");
                string root = Path.GetFullPath(KSPUtil.ApplicationRootPath);
                ProcessStartInfo start;
                if (Application.platform == RuntimePlatform.WindowsPlayer)
                {
                    string powershell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
                    if (!File.Exists(powershell)) throw new IOException("Windows PowerShell is unavailable. Restart KSP manually.");
                    const string script = "$p=Get-Process -Id ([int]$env:PS_RESTART_PID) -ErrorAction SilentlyContinue; " +
                        "if($p -and -not $p.WaitForExit(120000)){exit 1}; " +
                        "Start-Process -FilePath $env:PS_RESTART_EXE -WorkingDirectory $env:PS_RESTART_ROOT";
                    start = new ProcessStartInfo(powershell, "-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));
                }
                else if (Application.platform == RuntimePlatform.LinuxPlayer || Application.platform == RuntimePlatform.OSXPlayer)
                {
                    // Values are environment variables, not shell source. The timeout prevents a second game if quitting fails.
                    const string script = "i=0; while kill -0 $PS_RESTART_PID 2>/dev/null; do i=$((i+1)); [ $i -ge 120 ] && exit 1; sleep 1; done; cd \"$PS_RESTART_ROOT\" || exit 1; exec \"$PS_RESTART_EXE\"";
                    start = new ProcessStartInfo("/bin/sh", "-c \"" + script.Replace("\"", "\\\"") + "\"");
                }
                else throw new PlatformNotSupportedException("Restart this KSP installation manually.");
                start.UseShellExecute = false;
                start.CreateNoWindow = true;
                start.WorkingDirectory = root;
                start.EnvironmentVariables["PS_RESTART_PID"] = current.Id.ToString(CultureInfo.InvariantCulture);
                start.EnvironmentVariables["PS_RESTART_EXE"] = executable;
                start.EnvironmentVariables["PS_RESTART_ROOT"] = root;
                using (Process helper = Process.Start(start))
                    if (helper == null) throw new IOException("Could not start the restart helper.");
                Application.Quit();
            }
        }
    }
}
