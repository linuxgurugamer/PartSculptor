using System;
using System.IO;
using System.Text;

using static PartSculptor.PartExportLocalization;
using static PartSculptor.PartExportPaths;

namespace PartSculptor
{
    // Writes the reviewed plan without rebuilding it or consulting the editor window.
    internal static partial class WeldedPartExporter
    {
        internal static string Export(WeldPlan plan)
        {
            if (plan == null || !plan.CanExport || plan.FinalConfig == null || plan.ReferencePart == null ||
                plan.ReferencePart.Part == null || plan.ExportDirectory != WeldExportDirectory)
            {
                throw new InvalidOperationException("Review the weld and its destination before exporting.");
            }

            string name = plan.PartName;
            string error = NameError(name);
            if (error != null)
            {
                throw new ArgumentException(error);
            }

            string parent = WeldExportPath(plan.ExportDirectory);
            if (NameInUse(name, parent))
            {
                throw new IOException("A loaded part or export folder already has that name.");
            }

            if (plan.SaveAsSubassembly)
            {
                WeldedRuntimeLoader.ValidateNewSubassemblyName(name);
            }

            string displayDescription = plan.Description;
            string gameData = Path.GetFullPath(Path.Combine(KSPUtil.ApplicationRootPath, "GameData"));
            string destination = Path.Combine(parent, name);
            string temporary = Path.Combine(KSPUtil.ApplicationRootPath, ".PartSculptorWeld-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(WeldExportPath(WeldExportRoot + "/VAB"));
            Directory.CreateDirectory(WeldExportPath(WeldExportRoot + "/SPH"));
            Directory.CreateDirectory(parent);
            Directory.CreateDirectory(temporary);
            try
            {
                StaticMuWriter writer = new StaticMuWriter(plan.ReferencePart.Part, gameData, temporary, true, plan.StripCrew, null);
                writer.SaveWelded(plan, Path.Combine(temporary, "model.mu"));
                WriteLocalizedPartConfig(temporary, name, plan.FinalConfigText, plan.PartTitle, displayDescription);
                if (!string.IsNullOrEmpty(plan.FuelTankConfigText))
                {
                    File.WriteAllText(Path.Combine(temporary, "FuelTankTypes.cfg"), plan.FuelTankConfigText, new UTF8Encoding(false));
                }

                Directory.Move(temporary, destination);
                return destination;
            }
            finally
            {
                if (Directory.Exists(temporary))
                {
                    Directory.Delete(temporary, true);
                }
            }
        }
    }
}
