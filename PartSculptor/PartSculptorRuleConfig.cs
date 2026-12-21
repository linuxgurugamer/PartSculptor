using System.Collections.Generic;

namespace PartSculptor
{
    // Each PARTSCULPTOR root may provide any number of lock or rule nodes.
    // Preserve the patched database order for existing rule precedence.
    internal static class PartSculptorRuleConfig
    {
        internal static IEnumerable<ConfigNode> Nodes(string childName)
        {
            foreach (ConfigNode root in GameDatabase.Instance.GetConfigNodes("PARTSCULPTOR"))
                foreach (ConfigNode node in root.GetNodes(childName))
                    yield return node;
        }
    }
}
