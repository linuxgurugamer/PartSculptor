using System;
using System.Globalization;
using System.IO;

using static PartSculptor.RegisterToolbar;

namespace PartSculptor
{
    internal static class PartExportValidator
    {
        internal static ConfigNode Validate(string text, string name, string directory)
        {
            string error = PartExportPaths.NameError(name);
            if (error != null)
            {
                throw new InvalidOperationException(error);
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                throw new InvalidOperationException("The config is empty.");
            }
            // ConfigNode.Parse can be forgiving of incomplete braces. Check structural
            // lines first; braces in values and // comments are not node delimiters.
            int depth = 0;
            using (StringReader reader = new StringReader(text))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    int comment = line.IndexOf("//", StringComparison.Ordinal);
                    if (comment >= 0)
                    {
                        line = line.Substring(0, comment);
                    }

                    if (line.IndexOf('=') >= 0)
                    {
                        continue;
                    }

                    foreach (char c in line)
                    {
                        if (c == '{')
                        {
                            ++depth;
                        }
                        else if (c == '}' && --depth < 0)
                        {
                            throw new InvalidOperationException("Unmatched closing brace.");
                        }
                    }
                }
            }
            if (depth != 0)
            {
                throw new InvalidOperationException("Unmatched config braces. Put node braces on separate lines from values.");
            }

            var root = ConfigNode.Parse(text) ?? throw new InvalidOperationException("Cannot parse the config.");

            ConfigNode cfg;
            if (root.name == "PART")
            {
                cfg = root;
            }
            else
            {
                var parts = root.GetNodes("PART");
                if (parts.Length != 1 || root.nodes.Count != 1 || root.values.Count != 0)
                {
                    throw new InvalidOperationException("The export config must contain exactly one PART block.");
                }

                cfg = parts[0];
            }
            if (cfg.GetValues("name").Length != 1 || cfg.GetValue("name") != name)
            {
                throw new InvalidOperationException("The PART name must match the export name. Change the name in the export dialog instead.");
            }

            var models = cfg.GetNodes("MODEL");
            if (models.Length != 1 || models[0].GetValues("model").Length != 1 || models[0].GetValue("model") != directory + "/" + name + "/model" || cfg.GetValue("mesh") != null)
            {
                throw new InvalidOperationException("Keep the generated MODEL path and do not add a legacy mesh entry.");
            }

            foreach (string key in new[] { "scale", "rescaleFactor" })
            {
                double scale;
                if (cfg.GetValues(key).Length != 1 || !double.TryParse(cfg.GetValue(key), NumberStyles.Float, CultureInfo.InvariantCulture, out scale) || scale != 1d)
                {
                    throw new InvalidOperationException("Keep " + key + " = 1; the model is already scaled.");
                }
            }
            // TEMPORARY diagnostic: report every malformed module in the export.
            var modules = cfg.GetNodes("MODULE");
            var moduleErrors = new System.Text.StringBuilder();
            for (int i = 0; i < modules.Length; ++i)
            {
                var module = modules[i];
                string[] names = module.GetValues("name");
                // Identical duplicate names are harmless for validation; conflicting names are not.
                bool validName = names.Length > 0 && !string.IsNullOrWhiteSpace(names[0]);
                for (int j = 1; validName && j < names.Length; ++j)
                {
                    validName = string.Equals(names[0], names[j], StringComparison.Ordinal);
                }
                if (!validName)
                {
                    moduleErrors.AppendLine();
                    moduleErrors.AppendLine("MODULE #" + (i + 1) + " of " + modules.Length +
                        ": " + names.Length + " name value(s).");
                    for (int j = 0; j < names.Length; ++j)
                    {
                        moduleErrors.AppendLine("  name #" + (j + 1) + " = [" + names[j] + "]");
                    }
                    moduleErrors.AppendLine("Complete MODULE configuration:");
                    moduleErrors.AppendLine(module.ToString());
                }
            }
            if (moduleErrors.Length != 0)
            {
                string details = "Each MODULE needs one name. Exported part: " + name + "\n" + moduleErrors;
                Log.Error("[PartSculptor] " + details);
                throw new InvalidOperationException(details);
            }
            double mass;
            return cfg.GetValues("mass").Length != 1 || !double.TryParse(cfg.GetValue("mass"), NumberStyles.Float, CultureInfo.InvariantCulture, out mass) || !(mass > 0) || double.IsInfinity(mass)
                ? throw new InvalidOperationException("The exported part needs a positive, finite mass.")
                : cfg;
        }
    }
}
