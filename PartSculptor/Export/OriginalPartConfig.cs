namespace PartSculptor
{
    // Treat the selected node as read-only. Weld preparation copies it per instance.
    internal sealed class OriginalPartConfig
    {
        internal readonly string FilePath;
        internal readonly string FileText;
        // Null only for a comments-only snapshot in patched mode.
        internal readonly ConfigNode Config;

        internal OriginalPartConfig(string filePath, string fileText, ConfigNode config)
        {
            FilePath = filePath;
            FileText = fileText;
            Config = config;
        }
    }
}
