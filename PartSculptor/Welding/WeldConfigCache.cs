using System;
using System.Collections.Generic;
using System.IO;

namespace PartSculptor
{
    // One per open weld. The parsed roots are read-only. PrepareWeld makes a
    // private working copy for each instance before any module processing.
    internal sealed class WeldConfigCache
    {
        private sealed class Snapshot
        {
            internal long Length, WriteTime;
            internal string Text;
            internal ConfigNode Root;
            internal readonly Dictionary<string, OriginalPartConfig> Parts = new Dictionary<string, OriginalPartConfig>(StringComparer.Ordinal);
        }

        private readonly Dictionary<string, Snapshot> files = new Dictionary<string, Snapshot>(StringComparer.Ordinal);
        private readonly List<string> expired = new List<string>();

        internal void Clear()
        {
            files.Clear();
        }

        internal bool EvictChanged()
        {
            expired.Clear();
            foreach (var pair in files)
            {
                try
                {
                    FileInfo info = new FileInfo(pair.Key);
                    if (!info.Exists && pair.Value.Text == null)
                    {
                        continue;
                    }

                    if (info.Exists && info.Length == pair.Value.Length &&
                        info.LastWriteTimeUtc.Ticks == pair.Value.WriteTime)
                    {
                        continue;
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                expired.Add(pair.Key);
            }
            foreach (string path in expired)
            {
                files.Remove(path);
            }

            return expired.Count != 0;
        }

        private Snapshot Read(string path)
        {
            Snapshot file;
            if (files.TryGetValue(path, out file))
            {
                return file.Text == null ? throw new FileNotFoundException("Original part config not found: " + path) : file;
            }
            FileInfo info = new FileInfo(path);
            if (!info.Exists)
            {
                files.Add(path, new Snapshot { Length = -1 });
                throw new FileNotFoundException("Original part config not found: " + path);
            }
            file = new Snapshot
            {
                Length = info.Length,
                WriteTime = info.LastWriteTimeUtc.Ticks,
                Text = PartConfigLoader.ReadText(path)
            };
            files.Add(path, file);
            return file;
        }

        // Patched parts may have no literal PART node. Their source comments
        // are still available without parsing or matching a definition.
        internal OriginalPartConfig CommentsOnly(Part part)
        {
            string path = PartConfigLoader.OriginalPath(part);
            return new OriginalPartConfig(path, Read(path).Text, null);
        }

        internal OriginalPartConfig Original(Part part)
        {
            string path = PartConfigLoader.OriginalPath(part);
            var file = Read(path);
            if (file.Root == null)
            {
                file.Root = PartExportUtilities.ParseOriginalFile(path, file.Text);
            }

            OriginalPartConfig original;
            string name = part.partInfo.name;
            if (!file.Parts.TryGetValue(name, out original))
            {
                original = PartConfigLoader.Resolve(part.partInfo, path, file.Text, file.Root);
                file.Parts.Add(name, original);
            }
            return original;
        }
    }
}
