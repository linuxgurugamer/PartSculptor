using System;

namespace PartSculptor
{
    internal static class MorphedPartValidator
    {
        internal static void Validate(string text, string name)
        {
            var cfg = PartExportValidator.Validate(text, name, PartExportPaths.ExportDirectory);
            ValidateBakedModules(cfg);
        }

        internal static void ValidateBakedModule(string type)
        {
            if (PartExportPolicy.IsBaked(type) && !PartExportPolicy.ShouldOmit(type))
            {
                throw new InvalidOperationException("Cannot re-add baked module: " + type);
            }
        }

        internal static void ValidateBakedModules(ConfigNode cfg)
        {
            int markers = 0;
            foreach (ConfigNode module in cfg.GetNodes("MODULE"))
            {
                string type = module.GetValue("name");
                if (type == "ExcludePartSculptor")
                {
                    ++markers;
                }
                else
                {
                    ValidateBakedModule(type);
                }
            }
            if (markers > 1)
            {
                throw new InvalidOperationException("Use at most one ExcludePartSculptor module.");
            }
        }
    }
}
