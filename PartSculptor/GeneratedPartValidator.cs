using System;

namespace PartSculptor
{
    internal static class GeneratedPartValidator
    {
        internal static void Validate(string text, string name)
        {
            // Validate the draft before the generated part is relocated.
            var cfg = PartExportValidator.Validate(text, name, PartExportPaths.ExportDirectory);
            int markers = 0, sculptors = 0;
            foreach (ConfigNode module in cfg.GetNodes("MODULE"))
            {
                string type = module.GetValue("name");
                if (type == "ExcludePartSculptor")
                {
                    ++markers;
                }
                else if (type == "ModulePartSculptor")
                {
                    ++sculptors;
                }
                else
                {
                    MorphedPartValidator.ValidateBakedModule(type);
                }
            }
            if (sculptors != 1 || markers != 0 || cfg.GetValues("PartSculptorBakedExport").Length != 0)
            {
                throw new InvalidOperationException("Generated parts require exactly one ModulePartSculptor and no baked-export exclusion markers.");
            }
        }
    }
}
