// Per-user PartSculptor preferences and the Vessel Inspector settings dialog.
// Keeps user preferences outside the distributable Settings.cfg so upgrades
// do not reset them. Never writes settings to the craft's persistent data.
using System;
using System.IO;
using System.Globalization;

using ClickThroughFix;

using UnityEngine;

using static PartSculptor.RegisterToolbar;

namespace PartSculptor
{
    internal static class ScaleUserSettings
    {
        private const string NodeName = "PARTSCULPTOR_USER_SETTINGS";
        private static bool loaded;
        private static bool? matchNodeSizesDefault;
        private static bool? matchAttachedFacesDefault;
        private static bool? copyAttachedMorphStepsDefault;
        private static bool? hidePartSculptorPAWControls;
        private static bool? generateVertexCollisionFallback;
        private static bool? scaleChildrenDefault;
        private static bool? lockProportionsDefault;
        private static bool? lockMorphXZDefault;
        private static float morphSnapIncrement = 0.05f;
        private static float morphTipOpacity = 1f;
        private static bool useAlternateSkin;
        private static bool editorButtonsBelow;
        private static bool hideWeldingInstructions;
        internal static bool HideWeldingInstructions => hideWeldingInstructions;
        internal static bool EditorButtonsBelow => editorButtonsBelow;
        private static string exportPartNamePrefix = "", weldPartNamePrefix = "";
        internal static string ExportPartNamePrefix => exportPartNamePrefix;
        internal static string WeldPartNamePrefix => weldPartNamePrefix;
        internal static bool ValidPartNamePrefix(string value)
        {
            return value != null && value.Length <= 60 &&
                System.Text.RegularExpressions.Regex.IsMatch(value, @"\A[A-Za-z0-9_-]*\z");
        }
        // Opacity applies only to gizmo help backgrounds; text stays fully readable.
        internal static float MorphTipOpacity => morphTipOpacity;
        internal static bool UseAlternateSkin => useAlternateSkin;
        internal static bool IsValidMorphTipOpacity(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) &&
                value >= 0.1f && value <= 1f;
        }
        // The default is KSP's skin; the alternative is the IMGUI skin already
        // active in the host. Never modify HighLogic.Skin itself.
        internal static GUISkin WindowSkin(GUISkin host)
        {
            return useAlternateSkin || HighLogic.Skin == null ? host : HighLogic.Skin;
        }
        internal static float MorphSnapIncrement => morphSnapIncrement;
        internal static readonly float[] MorphSnapChoices = { 0.01f, 0.05f, 0.10f, 0.25f };
        internal static bool IsValidMorphSnap(float value)
        {
            foreach (float choice in MorphSnapChoices)
            {
                if (Math.Abs(choice - value) < 0.00001f)
                {
                    return true;
                }
            }

            return false;
        }

        internal static string UserSettingsPath => Path.Combine(KSPUtil.ApplicationRootPath,
                "GameData/PartSculptor/PluginData/UserSettings.cfg");

        // The GameData option is the fallback, even when the file is absent or
        // malformed. Only a valid user preference can override it.
        internal static void Load(ref bool matchDefault, ref bool childrenDefault,
            ref bool lockDefault, ref bool morphLockDefault, ref bool faceMatchDefault)
        {
            if (!loaded)
            {
                loaded = true;
                try
                {
                    if (File.Exists(UserSettingsPath))
                    {
                        ConfigNode root = ConfigNode.Load(UserSettingsPath);
                        if (root != null)
                        {
                            var n = (root.name == NodeName ? root : root.GetNode(NodeName)) ?? (root.name == "PARTSCULPTOR_USER_SETTINGS" ? root :
                                    root.GetNode("PARTSCULPTOR_USER_SETTINGS"));

                            if (n != null)
                            {
                                string exportPrefix = n.GetValue("exportPartNamePrefix") ?? "";
                                string weldPrefix = n.GetValue("weldPartNamePrefix") ?? "";
                                if (ValidPartNamePrefix(exportPrefix))
                                {
                                    exportPartNamePrefix = exportPrefix;
                                }

                                if (ValidPartNamePrefix(weldPrefix))
                                {
                                    weldPartNamePrefix = weldPrefix;
                                }

                                bool parsed;
                                if (bool.TryParse(n.GetValue("matchNodeSizesDefault"), out parsed))
                                {
                                    matchNodeSizesDefault = parsed;
                                }

                                if (bool.TryParse(n.GetValue("matchAttachedFacesDefault"), out parsed))
                                {
                                    matchAttachedFacesDefault = parsed;
                                }

                                if (bool.TryParse(n.GetValue("copyAttachedMorphStepsDefault"), out parsed))
                                {
                                    copyAttachedMorphStepsDefault = parsed;
                                }

                                if (bool.TryParse(n.GetValue("hidePartSculptorPAWControls"), out parsed))
                                {
                                    hidePartSculptorPAWControls = parsed;
                                }

                                if (bool.TryParse(n.GetValue("generateVertexCollisionFallback"), out parsed))
                                {
                                    generateVertexCollisionFallback = parsed;
                                }

                                if (bool.TryParse(n.GetValue("scaleChildrenDefault"), out parsed))
                                {
                                    scaleChildrenDefault = parsed;
                                }

                                if (bool.TryParse(n.GetValue("lockProportionsDefault"), out parsed))
                                {
                                    lockProportionsDefault = parsed;
                                }

                                if (bool.TryParse(n.GetValue("lockMorphXZDefault"), out parsed))
                                {
                                    lockMorphXZDefault = parsed;
                                }

                                float snap;
                                if (float.TryParse(n.GetValue("morphSnapIncrement"),
                                    NumberStyles.Float, CultureInfo.InvariantCulture, out snap) &&
                                    IsValidMorphSnap(snap))
                                {
                                    morphSnapIncrement = snap;
                                }

                                float opacity;
                                if (float.TryParse(n.GetValue("morphTipOpacity"),
                                    NumberStyles.Float, CultureInfo.InvariantCulture, out opacity) &&
                                    IsValidMorphTipOpacity(opacity))
                                {
                                    morphTipOpacity = opacity;
                                }

                                if (bool.TryParse(n.GetValue("useAlternateSkin"), out parsed))
                                {
                                    useAlternateSkin = parsed;
                                }

                                if (bool.TryParse(n.GetValue("editorButtonsBelow"), out parsed))
                                {
                                    editorButtonsBelow = parsed;
                                }

                                if (bool.TryParse(n.GetValue("hideWeldingInstructions"), out parsed))
                                {
                                    hideWeldingInstructions = parsed;
                                }
                            }
                        }
                    }
                }
                catch (Exception e)
                {
                    Log.Warning("Unable to read user settings: " + e);
                }
            }
            if (matchNodeSizesDefault.HasValue)
            {
                matchDefault = matchNodeSizesDefault.Value;
            }

            if (matchAttachedFacesDefault.HasValue)
            {
                faceMatchDefault = matchAttachedFacesDefault.Value;
            }

            if (copyAttachedMorphStepsDefault.HasValue)
            {
                Settings.CopyAttachedMorphStepsDefault = copyAttachedMorphStepsDefault.Value;
            }

            if (hidePartSculptorPAWControls.HasValue)
            {
                Settings.HidePartSculptorPAWControls = hidePartSculptorPAWControls.Value;
            }

            if (generateVertexCollisionFallback.HasValue)
            {
                Settings.GenerateVertexCollisionFallback = generateVertexCollisionFallback.Value;
            }

            if (scaleChildrenDefault.HasValue)
            {
                childrenDefault = scaleChildrenDefault.Value;
            }

            if (lockProportionsDefault.HasValue)
            {
                lockDefault = lockProportionsDefault.Value;
            }

            if (lockMorphXZDefault.HasValue)
            {
                morphLockDefault = lockMorphXZDefault.Value;
            }
        }

        // Keep the state from when Settings was opened, not from the most
        // recent Apply. Cancel can then roll back an Apply in the same session,
        // including restoring the original preferences file exactly.
        internal sealed class UserSettingsSnapshot
        {
            internal bool Loaded;
            internal bool? MatchNodeSizesDefault, ScaleChildrenDefault;
            internal bool? MatchAttachedFacesDefault;
            internal bool? CopyAttachedMorphStepsDefault;
            internal bool? HidePartSculptorPAWControls;
            internal bool? GenerateVertexCollisionFallback;
            internal bool? LockProportionsDefault, LockMorphXZDefault;
            internal float MorphSnapIncrement, MorphTipOpacity;
            internal bool UseAlternateSkin;
            internal bool EditorButtonsBelow;
            internal bool HideWeldingInstructions;
            internal string ExportPartNamePrefix, WeldPartNamePrefix;
            internal bool FileExisted;
            internal byte[] FileContents;
        }

        internal static bool TryCaptureSnapshot(out UserSettingsSnapshot snapshot,
            out string error)
        {
            snapshot = null;
            error = null;
            try
            {
                string path = UserSettingsPath;
                UserSettingsSnapshot captured = new UserSettingsSnapshot
                {
                    Loaded = loaded,
                    MatchNodeSizesDefault = matchNodeSizesDefault,
                    MatchAttachedFacesDefault = matchAttachedFacesDefault,
                    CopyAttachedMorphStepsDefault = copyAttachedMorphStepsDefault,
                    HidePartSculptorPAWControls = hidePartSculptorPAWControls,
                    GenerateVertexCollisionFallback = generateVertexCollisionFallback,
                    ScaleChildrenDefault = scaleChildrenDefault,
                    LockProportionsDefault = lockProportionsDefault,
                    LockMorphXZDefault = lockMorphXZDefault,
                    MorphSnapIncrement = morphSnapIncrement,
                    MorphTipOpacity = morphTipOpacity,
                    UseAlternateSkin = useAlternateSkin,
                    EditorButtonsBelow = editorButtonsBelow,
                    HideWeldingInstructions = hideWeldingInstructions,
                    ExportPartNamePrefix = exportPartNamePrefix,
                    WeldPartNamePrefix = weldPartNamePrefix,
                    FileExisted = File.Exists(path)
                };
                if (captured.FileExisted)
                {
                    captured.FileContents = File.ReadAllBytes(path);
                }

                snapshot = captured;
                return true;
            }
            catch (Exception e)
            {
                error = "Could not capture settings before opening: " + e.Message;
                Log.Error("" + error);
                return false;
            }
        }

        internal static bool RestoreSnapshot(UserSettingsSnapshot snapshot,
            bool appliedSinceOpening, out string error)
        {
            error = null;
            if (snapshot == null)
            {
                error = "No opening settings snapshot is available";
                return false;
            }
            string temporary = null;
            try
            {
                // Apply writes UserSettings.cfg immediately. On Cancel, undo
                // those writes too. Preserve the original bytes (and even the
                // original absence of a file) rather than saving new defaults.
                if (appliedSinceOpening)
                {
                    string path = UserSettingsPath;
                    if (snapshot.FileExisted)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        temporary = path + ".cancel.tmp";
                        File.WriteAllBytes(temporary, snapshot.FileContents);
                        if (File.Exists(path))
                        {
                            File.Replace(temporary, path, null);
                        }
                        else
                        {
                            File.Move(temporary, path);
                        }
                    }
                    else if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                }

                // Apply also changed cached settings used by the editor. Put
                // those back to their values at window opening, not Apply time.
                loaded = snapshot.Loaded;
                matchNodeSizesDefault = snapshot.MatchNodeSizesDefault;
                matchAttachedFacesDefault = snapshot.MatchAttachedFacesDefault;
                copyAttachedMorphStepsDefault = snapshot.CopyAttachedMorphStepsDefault;
                hidePartSculptorPAWControls = snapshot.HidePartSculptorPAWControls;
                generateVertexCollisionFallback = snapshot.GenerateVertexCollisionFallback;
                scaleChildrenDefault = snapshot.ScaleChildrenDefault;
                lockProportionsDefault = snapshot.LockProportionsDefault;
                lockMorphXZDefault = snapshot.LockMorphXZDefault;
                morphSnapIncrement = snapshot.MorphSnapIncrement;
                morphTipOpacity = snapshot.MorphTipOpacity;
                useAlternateSkin = snapshot.UseAlternateSkin;
                editorButtonsBelow = snapshot.EditorButtonsBelow;
                hideWeldingInstructions = snapshot.HideWeldingInstructions;
                exportPartNamePrefix = snapshot.ExportPartNamePrefix;
                weldPartNamePrefix = snapshot.WeldPartNamePrefix;
                return true;
            }
            catch (Exception e)
            {
                error = "Could not restore settings from when the window opened: " + e.Message;
                Log.Error("" + error);
                return false;
            }
            finally
            {
                if (temporary != null && File.Exists(temporary))
                {
                    try
                    {
                        File.Delete(temporary);
                    }
                    catch { }
                }
            }
        }

        internal static bool SaveDefaults(bool matchValue, bool childrenValue, bool lockValue, out string error)
        {
            return SaveDefaults(matchValue, childrenValue, lockValue,
                Settings.LockMorphXZDefault, morphSnapIncrement, out error);
        }

        internal static bool SaveDefaults(bool matchValue, bool childrenValue,
            bool lockValue, float snapValue, out string error)
        {
            return SaveDefaults(matchValue, childrenValue, lockValue,
                Settings.LockMorphXZDefault, snapValue, out error);
        }

        internal static bool SaveDefaults(bool matchValue, bool childrenValue,
            bool lockValue, bool morphLockValue, float snapValue, out string error)
        {
            return SaveDefaults(matchValue, childrenValue, lockValue, morphLockValue,
                snapValue, morphTipOpacity, useAlternateSkin, out error);
        }

        internal static bool SaveDefaults(bool matchValue, bool childrenValue,
            bool lockValue, bool morphLockValue, float snapValue, float opacityValue,
            bool alternateSkinValue, out string error)
        {
            return SaveDefaults(matchValue, childrenValue, lockValue, morphLockValue,
                snapValue, opacityValue, alternateSkinValue,
                Settings.MatchAttachedFacesDefault, out error);
        }

        internal static bool SaveDefaults(bool matchValue, bool childrenValue,
            bool lockValue, bool morphLockValue, float snapValue, float opacityValue,
            bool alternateSkinValue, bool faceMatchValue, out string error)
        {
            return SaveDefaults(matchValue, childrenValue, lockValue, morphLockValue,
                snapValue, opacityValue, alternateSkinValue, faceMatchValue,
                Settings.CopyAttachedMorphStepsDefault, out error);
        }

        internal static bool SaveDefaults(bool matchValue, bool childrenValue,
            bool lockValue, bool morphLockValue, float snapValue, float opacityValue,
            bool alternateSkinValue, bool faceMatchValue, bool copyStepsValue, out string error)
        {
            return SaveDefaults(matchValue, childrenValue, lockValue, morphLockValue,
                snapValue, opacityValue, alternateSkinValue, faceMatchValue,
                copyStepsValue, Settings.HidePartSculptorPAWControls, out error);
        }

        internal static bool SaveDefaults(bool matchValue, bool childrenValue,
            bool lockValue, bool morphLockValue, float snapValue, float opacityValue,
            bool alternateSkinValue, bool faceMatchValue, bool copyStepsValue,
            bool hidePawControls, out string error)
        {
            return SaveDefaults(matchValue, childrenValue, lockValue, morphLockValue,
                snapValue, opacityValue, alternateSkinValue, faceMatchValue, copyStepsValue,
                hidePawControls, Settings.GenerateVertexCollisionFallback, out error);
        }

        internal static bool SaveDefaults(bool matchValue, bool childrenValue,
            bool lockValue, bool morphLockValue, float snapValue, float opacityValue,
            bool alternateSkinValue, bool faceMatchValue, bool copyStepsValue,
            bool hidePawControls, bool generateCollisionFallback, out string error)
        {
            return SaveDefaults(matchValue, childrenValue, lockValue, morphLockValue,
                snapValue, opacityValue, alternateSkinValue, faceMatchValue, copyStepsValue,
                hidePawControls, generateCollisionFallback, exportPartNamePrefix, weldPartNamePrefix, out error);
        }

        internal static bool SaveDefaults(bool matchValue, bool childrenValue,
            bool lockValue, bool morphLockValue, float snapValue, float opacityValue,
            bool alternateSkinValue, bool faceMatchValue, bool copyStepsValue,
            bool hidePawControls, bool generateCollisionFallback, string exportPrefix, string weldPrefix, out string error)
        {
            return SaveDefaults(matchValue, childrenValue, lockValue, morphLockValue,
                snapValue, opacityValue, alternateSkinValue, faceMatchValue, copyStepsValue,
                hidePawControls, generateCollisionFallback, exportPrefix, weldPrefix, editorButtonsBelow, out error);
        }

        internal static bool SaveDefaults(bool matchValue, bool childrenValue,
            bool lockValue, bool morphLockValue, float snapValue, float opacityValue,
            bool alternateSkinValue, bool faceMatchValue, bool copyStepsValue,
            bool hidePawControls, bool generateCollisionFallback, string exportPrefix, string weldPrefix,
            bool buttonsBelowValue, out string error)
        {
            return SaveDefaults(matchValue, childrenValue, lockValue, morphLockValue,
                snapValue, opacityValue, alternateSkinValue, faceMatchValue, copyStepsValue,
                hidePawControls, generateCollisionFallback, exportPrefix, weldPrefix,
                buttonsBelowValue, hideWeldingInstructions, out error);
        }

        internal static bool SaveDefaults(bool matchValue, bool childrenValue,
            bool lockValue, bool morphLockValue, float snapValue, float opacityValue,
            bool alternateSkinValue, bool faceMatchValue, bool copyStepsValue,
            bool hidePawControls, bool generateCollisionFallback, string exportPrefix, string weldPrefix,
            bool buttonsBelowValue, bool hideWeldingInstructionsValue, out string error)
        {
            if (!ValidPartNamePrefix(exportPrefix) || !ValidPartNamePrefix(weldPrefix))
            {
                error = "Prefixes: up to 60 letters, numbers, underscores or dashes.";
                return false;
            }
            // Preserve the shipped cfg default unless the user changes the option.
            bool? fallbackPreference = generateVertexCollisionFallback;
            if (generateCollisionFallback != Settings.GenerateVertexCollisionFallback)
            {
                fallbackPreference = generateCollisionFallback;
            }

            error = null;
            if (!IsValidMorphTipOpacity(opacityValue))
            {
                error = "Morph tip opacity must be between 10% and 100%";
                return false;
            }
            if (!IsValidMorphSnap(snapValue))
            {
                error = "Unsupported morph snap increment";
                return false;
            }
            string temporary = null;
            try
            {
                string path = UserSettingsPath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                ConfigNode root = new ConfigNode();
                var node = root.AddNode(NodeName);
                node.AddValue("matchNodeSizesDefault", matchValue);
                node.AddValue("matchAttachedFacesDefault", faceMatchValue);
                node.AddValue("copyAttachedMorphStepsDefault", copyStepsValue);
                node.AddValue("hidePartSculptorPAWControls", hidePawControls);
                if (fallbackPreference.HasValue)
                {
                    node.AddValue("generateVertexCollisionFallback", fallbackPreference.Value);
                }

                node.AddValue("scaleChildrenDefault", childrenValue);
                node.AddValue("lockProportionsDefault", lockValue);
                node.AddValue("lockMorphXZDefault", morphLockValue);
                node.AddValue("morphSnapIncrement", snapValue.ToString("0.00", CultureInfo.InvariantCulture));
                node.AddValue("morphTipOpacity", opacityValue.ToString("0.00", CultureInfo.InvariantCulture));
                node.AddValue("useAlternateSkin", alternateSkinValue);
                node.AddValue("editorButtonsBelow", buttonsBelowValue);
                node.AddValue("hideWeldingInstructions", hideWeldingInstructionsValue);
                node.AddValue("exportPartNamePrefix", exportPrefix);
                node.AddValue("weldPartNamePrefix", weldPrefix);
                temporary = path + ".tmp";
                root.Save(temporary);
                if (File.Exists(path))
                {
                    File.Replace(temporary, path, null);
                }
                else
                {
                    File.Move(temporary, path);
                }

                loaded = true;
                matchNodeSizesDefault = matchValue;
                matchAttachedFacesDefault = faceMatchValue;
                copyAttachedMorphStepsDefault = copyStepsValue;
                hidePartSculptorPAWControls = hidePawControls;
                generateVertexCollisionFallback = fallbackPreference;
                Settings.GenerateVertexCollisionFallback = generateCollisionFallback;
                scaleChildrenDefault = childrenValue;
                lockProportionsDefault = lockValue;
                lockMorphXZDefault = morphLockValue;
                morphSnapIncrement = snapValue;
                morphTipOpacity = opacityValue;
                useAlternateSkin = alternateSkinValue;
                editorButtonsBelow = buttonsBelowValue;
                hideWeldingInstructions = hideWeldingInstructionsValue;
                exportPartNamePrefix = exportPrefix;
                weldPartNamePrefix = weldPrefix;
                Settings.MatchNodeSizesDefault = matchValue;
                Settings.MatchAttachedFacesDefault = faceMatchValue;
                Settings.CopyAttachedMorphStepsDefault = copyStepsValue;
                ModulePartSculptor.SetPAWControlsHidden(hidePawControls);
                Settings.ScaleChildrenDefault = childrenValue;
                Settings.LockProportionsDefault = lockValue;
                Settings.LockMorphXZDefault = morphLockValue;
                // Immediately update the shared editor option as well. Every
                // ModulePartSculptor PAW synchronizes from this flag in Update.
                ModulePartSculptor.MatchNodeSizesGlobal = matchValue;
                ModulePartSculptor.MatchAttachedFacesGlobal = faceMatchValue;
                ModulePartSculptor.CopyAttachedMorphStepsGlobal = copyStepsValue;
                ModulePartSculptor.ScaleChildrenGlobal = childrenValue;
                return true;
            }
            catch (Exception e)
            {
                error = "Could not save PartSculptor settings: " + e.Message;
                Log.Error("" + error);
                return false;
            }
            finally
            {
                if (temporary != null && File.Exists(temporary))
                {
                    try
                    {
                        File.Delete(temporary);
                    }
                    catch { }
                }
            }
        }

        // Save just this user preference without changing other editor defaults.
        internal static bool SaveHideWeldingInstructionsOnly(bool hidden, out string error)
        {
            error = null;
            string temporary = null;
            try
            {
                string path = UserSettingsPath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var root = (File.Exists(path) ? ConfigNode.Load(path) : new ConfigNode()) ?? throw new IOException("Unable to read existing user settings");

                var node = (root.name == NodeName ? root : root.GetNode(NodeName)) ?? root.AddNode(NodeName);

                node.SetValue("hideWeldingInstructions", hidden.ToString(), true);
                temporary = path + ".welding-instructions.tmp";
                root.Save(temporary);
                if (File.Exists(path))
                {
                    File.Replace(temporary, path, null);
                }
                else
                {
                    File.Move(temporary, path);
                }

                loaded = true;
                hideWeldingInstructions = hidden;
                return true;
            }
            catch (Exception e)
            {
                error = "Cannot save welding instructions visibility: " + e.Message;
                Log.Warning(error);
                return false;
            }
            finally
            {
                if (temporary != null && File.Exists(temporary))
                {
                    try
                    {
                        File.Delete(temporary);
                    }
                    catch { }
                }
            }
        }

        // Save only this preference: do not reset live editor toggles or
        // overwrite unrelated settings with the Settings window's draft.
        internal static bool SaveCollisionFallbackOnly(bool enabled, out string error)
        {
            error = null;
            string temporary = null;
            try
            {
                string path = UserSettingsPath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var root = (File.Exists(path) ? ConfigNode.Load(path) : new ConfigNode()) ?? throw new IOException("Unable to read existing user settings");

                var node = (root.name == NodeName ? root : root.GetNode(NodeName)) ?? root.AddNode(NodeName);

                node.SetValue("generateVertexCollisionFallback", enabled.ToString(), true);
                temporary = path + ".collision.tmp";
                root.Save(temporary);
                if (File.Exists(path))
                {
                    File.Replace(temporary, path, null);
                }
                else
                {
                    File.Move(temporary, path);
                }

                loaded = true;
                generateVertexCollisionFallback = enabled;
                Settings.GenerateVertexCollisionFallback = enabled;
                return true;
            }
            catch (Exception e)
            {
                error = "Cannot save vertex collision fallback: " + e.Message;
                Log.Warning(error);
                return false;
            }
            finally
            {
                if (temporary != null && File.Exists(temporary))
                {
                    try
                    {
                        File.Delete(temporary);
                    }
                    catch { }
                }
            }
        }

        // A small, immediate preference write used by the All Controls window.
        // Preserve all the existing user settings; do not overwrite other
        // unsaved settings-window choices with stale defaults.
        internal static bool SaveHidePAWOnly(bool hidden, out string error)
        {
            error = null;
            string temporary = null;
            try
            {
                string path = UserSettingsPath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var root = (File.Exists(path) ? ConfigNode.Load(path) : null) ?? new ConfigNode();

                var node = (root.name == NodeName ? root : root.GetNode(NodeName)) ?? root.AddNode(NodeName);

                if (node.HasValue("hidePartSculptorPAWControls"))
                {
                    node.SetValue("hidePartSculptorPAWControls", hidden.ToString(), true);
                }
                else
                {
                    node.AddValue("hidePartSculptorPAWControls", hidden);
                }

                temporary = path + ".paw.tmp";
                root.Save(temporary);
                if (File.Exists(path))
                {
                    File.Replace(temporary, path, null);
                }
                else
                {
                    File.Move(temporary, path);
                }

                loaded = true;
                hidePartSculptorPAWControls = hidden;
                ModulePartSculptor.SetPAWControlsHidden(hidden);
                return true;
            }
            catch (Exception e)
            {
                error = "Cannot save PAW visibility: " + e.Message;
                Log.Warning(error);
                return false;
            }
            finally
            {
                if (temporary != null && File.Exists(temporary))
                {
                    try
                    {
                        File.Delete(temporary);
                    }
                    catch { }
                }
            }
        }
    }

    internal sealed class ScaleSettingsWindow
    {
        private const int WindowId = 0x515338;
        private static ScaleSettingsWindow activeWindow;

        // A PG change is an immediate preference write, like Apply. If the
        // dialog is open, synchronize its draft and include the write in its
        // existing Cancel transaction (opening snapshot and disk rollback).
        internal static bool SetCollisionFallbackFromPG(bool enabled, out string error)
        {
            if (!ScaleUserSettings.SaveCollisionFallbackOnly(enabled, out error))
            {
                return false;
            }

            if (activeWindow != null && activeWindow.visible)
            {
                activeWindow.generateCollisionFallback = enabled;
                activeWindow.appliedSinceOpening = true;
            }
            return true;
        }

        // As with other immediate preferences, synchronize an open Settings
        // dialog so a subsequent Apply cannot overwrite this with a stale draft.
        internal static bool SetHideWeldingInstructionsFromWelder(bool hidden, out string error)
        {
            if (!ScaleUserSettings.SaveHideWeldingInstructionsOnly(hidden, out error))
            {
                return false;
            }

            if (activeWindow != null && activeWindow.visible)
            {
                activeWindow.hideWeldingInstructions = hidden;
                activeWindow.appliedSinceOpening = true;
            }
            return true;
        }

        private Rect windowRect = new Rect(180f, 130f, 510f, 560f);
        private Vector2 optionsScroll;
        private bool visible;
        private bool matchNodeDefault;
        private bool matchFacesDefault;
        private bool copyStepsDefault;
        private bool hidePawControls;
        private bool generateCollisionFallback;
        private bool childrenDefault;
        private bool lockDefault;
        private bool morphLockDefault;
        private int snapSelection;
        private float tipOpacity;
        private bool alternateSkin;
        private bool buttonsBelow;
        private bool hideWeldingInstructions;
        private string exportPrefix = "", weldPrefix = "";
        private bool savePending;
        private bool applyPending;
        private bool cancelPending;
        private string status = "";

        // Cancel returns to the exact values from when the window opened,
        // even if Apply was clicked one or more times in this session.
        private struct OpeningSettings
        {
            internal bool MatchNodes, MatchFaces, CopySteps, StretchChildren, LockProportions, LockMorphXZ;
            internal bool HidePAWControls;
            internal bool GenerateCollisionFallback;
            internal int SnapSelection;
            internal float TipOpacity;
            internal bool AlternateSkin;
            internal bool ButtonsBelow;
            internal bool HideWeldingInstructions;
            internal string ExportPrefix, WeldPrefix;
            // Session-level PAW toggles can differ from the default settings.
            internal bool ActiveMatchNodes, ActiveMatchFaces, ActiveCopySteps, ActiveStretchChildren;
        }
        private OpeningSettings opened;
        private ScaleUserSettings.UserSettingsSnapshot openingPreferences;
        private bool appliedSinceOpening;

        private void CaptureOpeningSettings()
        {
            opened.MatchNodes = matchNodeDefault;
            opened.MatchFaces = matchFacesDefault;
            opened.CopySteps = copyStepsDefault;
            opened.HidePAWControls = hidePawControls;
            opened.GenerateCollisionFallback = generateCollisionFallback;
            opened.StretchChildren = childrenDefault;
            opened.LockProportions = lockDefault;
            opened.LockMorphXZ = morphLockDefault;
            opened.SnapSelection = snapSelection;
            opened.TipOpacity = tipOpacity;
            opened.AlternateSkin = alternateSkin;
            opened.ButtonsBelow = buttonsBelow;
            opened.HideWeldingInstructions = hideWeldingInstructions;
            opened.ExportPrefix = exportPrefix;
            opened.WeldPrefix = weldPrefix;
            opened.ActiveMatchNodes = ModulePartSculptor.MatchNodeSizesGlobal;
            opened.ActiveMatchFaces = ModulePartSculptor.MatchAttachedFacesGlobal;
            opened.ActiveCopySteps = ModulePartSculptor.CopyAttachedMorphStepsGlobal;
            opened.ActiveStretchChildren = ModulePartSculptor.ScaleChildrenGlobal;
        }

        private void RestoreOpeningSettings()
        {
            matchNodeDefault = opened.MatchNodes;
            matchFacesDefault = opened.MatchFaces;
            copyStepsDefault = opened.CopySteps;
            hidePawControls = opened.HidePAWControls;
            generateCollisionFallback = opened.GenerateCollisionFallback;
            childrenDefault = opened.StretchChildren;
            lockDefault = opened.LockProportions;
            morphLockDefault = opened.LockMorphXZ;
            snapSelection = opened.SnapSelection;
            tipOpacity = opened.TipOpacity;
            alternateSkin = opened.AlternateSkin;
            buttonsBelow = opened.ButtonsBelow;
            hideWeldingInstructions = opened.HideWeldingInstructions;
            exportPrefix = opened.ExportPrefix;
            weldPrefix = opened.WeldPrefix;

            // Restore the original editor defaults and live PAW toggles,
            // including changes that Apply made while this dialog was open.
            Settings.MatchNodeSizesDefault = opened.MatchNodes;
            Settings.MatchAttachedFacesDefault = opened.MatchFaces;
            Settings.CopyAttachedMorphStepsDefault = opened.CopySteps;
            ModulePartSculptor.SetPAWControlsHidden(opened.HidePAWControls);
            Settings.GenerateVertexCollisionFallback = opened.GenerateCollisionFallback;
            Settings.ScaleChildrenDefault = opened.StretchChildren;
            Settings.LockProportionsDefault = opened.LockProportions;
            Settings.LockMorphXZDefault = opened.LockMorphXZ;
            ModulePartSculptor.MatchNodeSizesGlobal = opened.ActiveMatchNodes;
            ModulePartSculptor.MatchAttachedFacesGlobal = opened.ActiveMatchFaces;
            ModulePartSculptor.CopyAttachedMorphStepsGlobal = opened.ActiveCopySteps;
            ModulePartSculptor.ScaleChildrenGlobal = opened.ActiveStretchChildren;
        }

        internal void Toggle()
        {
            if (visible)
            {
                Close();
            }
            else
            {
                Open();
            }
        }

        private void Open()
        {
            Settings.Load();
            matchNodeDefault = Settings.MatchNodeSizesDefault;
            matchFacesDefault = Settings.MatchAttachedFacesDefault;
            copyStepsDefault = Settings.CopyAttachedMorphStepsDefault;
            hidePawControls = Settings.HidePartSculptorPAWControls;
            generateCollisionFallback = Settings.GenerateVertexCollisionFallback;
            childrenDefault = Settings.ScaleChildrenDefault;
            lockDefault = Settings.LockProportionsDefault;
            morphLockDefault = Settings.LockMorphXZDefault;
            tipOpacity = ScaleUserSettings.MorphTipOpacity;
            alternateSkin = ScaleUserSettings.UseAlternateSkin;
            buttonsBelow = ScaleUserSettings.EditorButtonsBelow;
            hideWeldingInstructions = ScaleUserSettings.HideWeldingInstructions;
            exportPrefix = ScaleUserSettings.ExportPartNamePrefix;
            weldPrefix = ScaleUserSettings.WeldPartNamePrefix;
            snapSelection = 1;
            for (int i = 0; i < ScaleUserSettings.MorphSnapChoices.Length; ++i)
            {
                if (Math.Abs(ScaleUserSettings.MorphSnapIncrement -
                    ScaleUserSettings.MorphSnapChoices[i]) < 0.00001f)
                {
                    snapSelection = i;
                }
            }

            string snapshotError;
            ScaleUserSettings.UserSettingsSnapshot preferences;
            if (!ScaleUserSettings.TryCaptureSnapshot(out preferences, out snapshotError))
            {
                return;
            }

            openingPreferences = preferences;
            CaptureOpeningSettings();
            appliedSinceOpening = false;
            status = "";
            savePending = false;
            applyPending = false;
            cancelPending = false;
            optionsScroll = Vector2.zero;
            visible = true;
            activeWindow = this;
            ClampWindowToScreen();
        }

        internal void Close()
        {
            visible = false;
            if (activeWindow == this)
            {
                activeWindow = null;
            }

            savePending = false;
            applyPending = false;
            cancelPending = false;
        }

        // Process clicks outside IMGUI so the window always has a stable
        // control tree throughout Layout/Repaint events.
        internal void ProcessPending()
        {
            // Cancel always restores the opening snapshot, even following
            // multiple Apply clicks. Applied preferences are rolled back on disk.
            if (cancelPending)
            {
                cancelPending = false;
                string restoreError;
                if (!ScaleUserSettings.RestoreSnapshot(openingPreferences,
                    appliedSinceOpening, out restoreError))
                {
                    status = restoreError;
                    return; // Keep the window open if disk rollback failed.
                }
                RestoreOpeningSettings();
                Close();
                return;
            }
            if (!visible || (!savePending && !applyPending))
            {
                return;
            }

            bool closeAfterSaving = savePending;
            savePending = false;
            applyPending = false;
            string error;
            if (ScaleUserSettings.SaveDefaults(matchNodeDefault, childrenDefault, lockDefault,
                morphLockDefault, ScaleUserSettings.MorphSnapChoices[snapSelection],
                tipOpacity, alternateSkin, matchFacesDefault, copyStepsDefault,
                hidePawControls, generateCollisionFallback, exportPrefix, weldPrefix, buttonsBelow,
                hideWeldingInstructions, out error))
            {
                appliedSinceOpening = true;
                if (closeAfterSaving)
                {
                    Close();
                }
                else
                {
                    status = "Settings applied.";
                }
            }
            else
            {
                status = error;
            }
        }

        // Keep the entire footer accessible, not just the title bar. Small
        // screens get a shorter, scrollable settings area instead of clipped
        // Save/Apply/Cancel buttons below the screen edge.
        private void ClampWindowToScreen()
        {
            windowRect.width = Mathf.Min(510f, Mathf.Max(240f, Screen.width - 16f));
            windowRect.height = Mathf.Min(560f, Mathf.Max(180f, Screen.height - 36f));
            windowRect.x = Mathf.Clamp(windowRect.x, 0f,
                Mathf.Max(0f, Screen.width - windowRect.width));
            windowRect.y = Mathf.Clamp(windowRect.y, 0f,
                Mathf.Max(0f, Screen.height - windowRect.height));
        }

        internal void Draw()
        {
            if (!visible)
            {
                return;
            }

            ClampWindowToScreen();
            windowRect = ClickThruBlocker.GUIWindow(WindowId, windowRect,
                DrawContents, "PartSculptor - Settings");
            ClampWindowToScreen();
        }

        private void DrawContents(int id)
        {
            GUILayout.Space(24f);
            // The footer is outside this scroll view, so all three buttons
            // remain reachable at any KSP UI scale or screen height.
            optionsScroll = GUILayout.BeginScrollView(optionsScroll, false, true,
                GUILayout.Height(Mathf.Max(75f, windowRect.height - 143f)));
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Editor_defaults"), GUI.skin.label);
            matchNodeDefault = GUILayout.Toggle(matchNodeDefault,
                new GUIContent(global::KSP.Localization.Localizer.Format("#PartSculptor_Match_node_sizes_by_defau"),
                    global::KSP.Localization.Localizer.Format("#PartSculptor_When_enabled_newly_attach")));
            matchFacesDefault = GUILayout.Toggle(matchFacesDefault,
                new GUIContent(global::KSP.Localization.Localizer.Format("#PartSculptor_Match_attached_faces_by_d"),
                    "On a NEW stack attachment, fit the child's touching end to the parent's morphed face. " +
                    "Also keep already attached stack faces matched during live Morph edits, " +
                    "from either parent or child; the opposite end remains unchanged."));
            copyStepsDefault = GUILayout.Toggle(copyStepsDefault,
                new GUIContent(global::KSP.Localization.Localizer.Format("#PartSculptor_Mirror_incremental_morph_"),
                    "During a live Morph edit, MIRROR the actual movement of the four " +
                    "connecting corners, compensating for any child rotation caused by " +
                    "the tilted node. Prior face differences are preserved when safe. " +
                    "This works on its own and takes precedence over Match attached faces for live edits. " +
                    "New part placement uses Match attached faces as before."));
            hidePawControls = GUILayout.Toggle(hidePawControls,
                new GUIContent(global::KSP.Localization.Localizer.Format("#PartSculptor_Hide_PartSculptor_PAW_con"),
                    "When enabled, the PAW keeps the control-window and Weld parts buttons. " +
                    "The all-controls window follows the selected editor part."));
            childrenDefault = GUILayout.Toggle(childrenDefault,
                new GUIContent(global::KSP.Localization.Localizer.Format("#PartSculptor_Stretch_children_by_defau"),
                    global::KSP.Localization.Localizer.Format("#PartSculptor_Sets_the_shared_Stretch_c")));
            lockDefault = GUILayout.Toggle(lockDefault,
                new GUIContent(global::KSP.Localization.Localizer.Format("#PartSculptor_Lock_proportions_by_defau"),
                    global::KSP.Localization.Localizer.Format("#PartSculptor_Used_by_new_parts_saved_c")));
            morphLockDefault = GUILayout.Toggle(morphLockDefault,
                new GUIContent(global::KSP.Localization.Localizer.Format("#PartSculptor_Lock_X_Z_by_default"),
                    "New parts link X/Z during ordinary scaling and Morph resizing. " +
                    "Existing saved part choices are preserved."));
            GUILayout.Space(8f);
            GUILayout.Label(new GUIContent(global::KSP.Localization.Localizer.Format("#PartSculptor_Face_morph_snap_increment"),
                global::KSP.Localization.Localizer.Format("#PartSculptor_Shift_constrains_resize_a")));
            snapSelection = GUILayout.SelectionGrid(snapSelection,
                new[] { "0.01", "0.05", "0.10", "0.25" }, 4);
            GUILayout.Space(8f);
            GUILayout.Label(new GUIContent("Morph tip opacity: " +
                Mathf.RoundToInt(tipOpacity * 100f) + "%",
                global::KSP.Localization.Localizer.Format("#PartSculptor_Opacity_of_Stretch_Face_M")));
            tipOpacity = GUILayout.HorizontalSlider(tipOpacity, 0.1f, 1f);
            // Clamp/round slider precision before saving to make repeat saves stable.
            tipOpacity = Mathf.Round(Mathf.Clamp(tipOpacity, 0.1f, 1f) * 100f) / 100f;
            alternateSkin = GUILayout.Toggle(alternateSkin,
                new GUIContent(global::KSP.Localization.Localizer.Format("#PartSculptor_Use_alternate_skin"),
                    global::KSP.Localization.Localizer.Format("#PartSculptor_Use_the_host_Unity_IMGUI_")));
            GUILayout.Space(8f);
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_PartSculptor_editor_tools"));
            GUILayout.Space(8f);
            generateCollisionFallback = GUILayout.Toggle(generateCollisionFallback,
                new GUIContent(global::KSP.Localization.Localizer.Format("#PartSculptor_Generate_vertex_collision"),
                    "Generate a convex collider from the visual mesh only when no compatible native collider exists. " +
                    "Applies to subsequent geometry operations without restarting. " +
                    "Generated colliders can fill holes or overlap existing geometry."));
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Keep_this_enabled_for_cra"));
            GUILayout.Space(8f);
            hideWeldingInstructions = GUILayout.Toggle(hideWeldingInstructions,
                new GUIContent(global::KSP.Localization.Localizer.Format("#PartSculptor_Hide_welding_help_button"),
                    global::KSP.Localization.Localizer.Format("#PartSculptor_Hide_the_button_the_next_")));
            GUILayout.Space(8f);
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Part_name_prefixes"));
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Exported_part_prefix_opti"));
            exportPrefix = GUILayout.TextField(exportPrefix, 60);
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Welded_part_prefix_option"));
            weldPrefix = GUILayout.TextField(weldPrefix, 60);
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Letters_numbers_underscor"));
            GUILayout.Label("Match node sizes, Match attached faces, Copy morph steps, and Stretch children update now; " +
                "Lock proportions and Lock X/Z apply to new parts only.");
            GUILayout.EndScrollView();
            GUILayout.Label(status, GUILayout.Height(24f));
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Save"), GUILayout.Height(28f)))
                {
                    savePending = true;
                }

                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Apply"), GUILayout.Height(28f)))
                {
                    applyPending = true;
                }

                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Cancel"), GUILayout.Height(28f)) | WindowCloseButton.Draw(windowRect))
                {
                    cancelPending = true;
                }
            }
            // Unclaimed mouse events anywhere in the window can move it.
            // Draw interactive controls first so they retain mouse priority.
            GUI.DragWindow();
        }
    }
}
