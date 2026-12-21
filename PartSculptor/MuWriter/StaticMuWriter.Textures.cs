using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

using UnityEngine;

namespace PartSculptor
{
    internal sealed partial class StaticMuWriter
    {
        private int TextureIndex(Texture tex, bool normal)
        {
            for (int i = 0; i < textures.Count; ++i)
            {
                if (textures[i].Texture == tex && textures[i].Normal == normal)
                {
                    return i;
                }
            }

            string source = ResolveTexture(tex, normal);
            string stem = "texture_" + textures.Count.ToString("D3", CultureInfo.InvariantCulture) + (normal ? "_NRM" : "");
            string file;
            if (source != null)
            {
                file = stem + Path.GetExtension(source).ToLowerInvariant();
                File.Copy(source, Path.Combine(folder, file));
            }
            else
            {
                // Only welded exports permit a color texture snapshot fallback.
                // Normal maps must retain their original encoded channels.
                file = stem + ".png";
                WriteWeldTextureSnapshot(tex, Path.Combine(folder, file));
            }
            textures.Add(new TextureRecord { Texture = tex, Normal = normal, FileName = file });
            return textures.Count - 1;
        }
        private static readonly string[] TextureExtensions = { ".dds", ".png", ".mbm", ".tga", ".jpg", ".jpeg" };
        private string ResolveTexture(Texture tex, bool normal)
        {
            // Match a real GameDatabase texture by object identity. Never guess from
            // a basename alone, or re-encode a GPU-compressed normal map as a PNG.
            string prefix = gameData.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string url = (tex.name ?? "").Replace('\\', '/');
            // Prefer the actual file record for a verified live texture. A second
            // URL lookup may return a different object (especially for normal maps).
            // Only inspect the normalMap property on named candidates: it can lazily
            // create a converted texture, so do not invoke it for the entire database.
            var database = GameDatabase.Instance;
            if (database != null && database.databaseTexture != null)
            {
                foreach (var entry in database.databaseTexture)
                {
                    if (entry == null)
                    {
                        continue;
                    }

                    bool named = string.Equals(entry.name, url, StringComparison.OrdinalIgnoreCase) ||
                        (entry.file != null && string.Equals(entry.file.url, url, StringComparison.OrdinalIgnoreCase));
                    bool direct = entry.texture == tex;
                    if (!direct && !named)
                    {
                        continue;
                    }

                    bool verified = normal ? (direct && entry.isNormalMap) || entry.normalMap == tex : direct;
                    if (verified && entry.file != null && !string.IsNullOrEmpty(entry.file.fullPath))
                    {
                        string registeredPath = Path.GetFullPath(entry.file.fullPath);
                        if (registeredPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                            Array.IndexOf(TextureExtensions, Path.GetExtension(registeredPath).ToLowerInvariant()) >= 0 &&
                            File.Exists(registeredPath))
                        {
                            WeldVariantLog.Info("[weld-texture] verified database source: " + tex.name +
                                "; normal=" + normal + "; file=" + registeredPath);
                            return registeredPath;
                        }
                    }
                    if (normal && (named || direct))
                    {
                        WeldVariantLog.Info("[weld-texture] normal source candidate: " + tex.name +
                            "; database name=" + entry.name + "; direct=" + direct +
                            "; isNormalMap=" + entry.isNormalMap + "; verified=" + verified +
                            "; file=" + (entry.file == null ? "<none>" : entry.file.fullPath));
                    }
                    // Keep the original verified URL fallback for entries without
                    // usable file metadata. Never accept a path on name alone.
                    if (entry.texture != tex || string.IsNullOrEmpty(entry.name))
                    {
                        continue;
                    }

                    string entryPath = Path.GetFullPath(Path.Combine(gameData, entry.name));
                    if (!entryPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    foreach (string ext in TextureExtensions)
                    {
                        string candidate = entryPath.EndsWith(ext, StringComparison.OrdinalIgnoreCase) ? entryPath : entryPath + ext;
                        if (File.Exists(candidate) && MatchesTexture(candidate, prefix, tex, normal))
                        {
                            return candidate;
                        }
                    }
                }
            }

            string path = null;
            string stem = null;
            try
            {
                path = Path.GetFullPath(Path.Combine(gameData, url));
                stem = Path.GetFileNameWithoutExtension(url);
            }
            catch (ArgumentException) { } // A runtime texture name need not be a legal file path.
            catch (NotSupportedException) { }
            catch (PathTooLongException) { }
            if (path != null && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                foreach (string ext in TextureExtensions)
                {
                    string candidate = path.EndsWith(ext, StringComparison.OrdinalIgnoreCase) ? path : path + ext;
                    if (File.Exists(candidate) && MatchesTexture(candidate, prefix, tex, normal))
                    {
                        return candidate;
                    }
                }
            }
            // Some loaded normal maps are cloned or converted by KSP/mods and
            // no longer compare equal to the database object. A complete asset
            // URL is stronger evidence than a basename. Use its unique existing
            // source file, preserving encoded channels, before scanning all of GameData.
            if (normal)
            {
                string namedSource = ResolveQualifiedNormalSource(url, prefix);
                if (namedSource != null)
                {
                    return namedSource;
                }
            }
            if (!string.IsNullOrEmpty(stem))
            {
                foreach (string file in Directory.EnumerateFiles(gameData, "*", SearchOption.AllDirectories))
                {
                    if (!string.Equals(Path.GetFileNameWithoutExtension(file), stem, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (Array.IndexOf(TextureExtensions, Path.GetExtension(file).ToLowerInvariant()) < 0)
                    {
                        continue;
                    }

                    if (MatchesTexture(file, prefix, tex, normal))
                    {
                        return file;
                    }
                }
            }

            return bakeSkinnedMeshes && !normal && tex is Texture2D
                ? (string)null
                : throw new InvalidOperationException("Texture has no identifiable source asset: " + tex.name +
                (normal ? ". Normal maps require a verified source asset." : ". Runtime-generated textures are not supported for this export or texture type."));
        }
        // Only accept full, GameData-relative asset names with no traversal or
        // absolute paths. Do not substitute another file with the same basename.
        private string ResolveQualifiedNormalSource(string url, string prefix)
        {
            if (string.IsNullOrEmpty(url) || url.IndexOf('/') < 0 || url.StartsWith("/", StringComparison.Ordinal) ||
                url.IndexOf(':') >= 0 || url.Split('/').Any(segment => segment.Length == 0 || segment == "." || segment == ".."))
            {
                return null;
            }

            HashSet<string> candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string assetPath = Path.GetFullPath(Path.Combine(gameData, url));
                if (!assetPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                string extension = Path.GetExtension(assetPath).ToLowerInvariant();
                bool explicitExtension = Array.IndexOf(TextureExtensions, extension) >= 0;
                if (explicitExtension)
                {
                    if (File.Exists(assetPath))
                    {
                        candidates.Add(assetPath);
                    }
                }
                else
                {
                    foreach (string ext in TextureExtensions)
                    {
                        if (File.Exists(assetPath + ext))
                        {
                            candidates.Add(assetPath + ext);
                        }
                    }
                }

                string assetUrl = explicitExtension ? url.Substring(0, url.Length - extension.Length) : url;
                var database = GameDatabase.Instance;
                if (database != null && database.databaseTexture != null)
                {
                    foreach (var entry in database.databaseTexture)
                    {
                        if (entry == null || entry.file == null || string.IsNullOrEmpty(entry.file.fullPath))
                        {
                            continue;
                        }

                        if (!string.Equals(entry.name, assetUrl, StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(entry.file.url, assetUrl, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        string registeredPath = Path.GetFullPath(entry.file.fullPath);
                        if (registeredPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                            Array.IndexOf(TextureExtensions, Path.GetExtension(registeredPath).ToLowerInvariant()) >= 0 &&
                            File.Exists(registeredPath))
                        {
                            candidates.Add(registeredPath);
                        }
                    }
                }
            }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (PathTooLongException) { return null; }
            if (candidates.Count == 1)
            {
                string source = candidates.First();
                WeldVariantLog.Warning("[weld-texture] exact normal asset URL fallback (texture object identity differs): " + url +
                    "; file=" + source);
                return source;
            }
            WeldVariantLog.Warning("[weld-texture] exact normal asset URL unresolved: " + url +
                "; source candidates=" + candidates.Count + "; files=" + string.Join(", ", candidates.ToArray()));
            return null;
        }

        private static bool MatchesTexture(string file, string prefix, Texture tex, bool normal)
        {
            string relative = file.Substring(prefix.Length).Replace('\\', '/');
            string url = relative.Substring(0, relative.Length - Path.GetExtension(relative).Length);
            return GameDatabase.Instance.GetTexture(url, normal) == tex;
        }
    }
}
