using System;
using System.Globalization;
using UnityEngine;

namespace PartSculptor
{
    // Config-only legacy engine conversion. Synthetic MU transforms are emitted by
    // the welder, never by adding objects/components to the editor vessel.
    internal static class LegacyEngineFXConverter
    {
        internal static bool IsLegacyEngine(ConfigNode module)
        { return module.GetValue("name") == "ModuleEngines"; }

        internal static string EffectField(string group)
        {
            switch (group.Trim().ToLowerInvariant())
            {
                case "running": case "power": return "powerEffectName";
                case "engage": return "engageEffectName";
                case "disengage": return "disengageEffectName";
                case "flameout": return "flameoutEffectName";
                default: return null;
            }
        }

        internal sealed class Definition
        {
            internal string Asset, Field;
            internal bool Audio;
            internal Vector3 Position, Direction;
            internal bool Continuous { get { return Field == "powerEffectName"; } }
        }

        internal static bool IsEngineEffect(ConfigNode.Value value)
        {
            if (!value.name.StartsWith("sound_", StringComparison.OrdinalIgnoreCase) && !value.name.StartsWith("fx_", StringComparison.OrdinalIgnoreCase)) return false;
            string[] fields = value.value.Split(',');
            return EffectField(fields[fields.Length - 1]) != null;
        }

        internal static Definition Parse(ConfigNode.Value value)
        {
            bool audio = value.name.StartsWith("sound_", StringComparison.OrdinalIgnoreCase);
            bool particle = value.name.StartsWith("fx_", StringComparison.OrdinalIgnoreCase);
            if (!audio && !particle) return null;
            string[] fields = value.value.Split(',');
            string field = EffectField(fields[fields.Length - 1]);
            if (field == null) return null; // e.g. decouple: not an engine effect
            var definition = new Definition { Asset = value.name, Field = field, Audio = audio };
            if (audio)
            {
                if (fields.Length != 1) throw new InvalidOperationException("Invalid legacy engine sound: " + value.name + " = " + value.value);
                return definition;
            }
            if (fields.Length != 7) throw new InvalidOperationException("Invalid legacy engine particle: " + value.name + " = " + value.value);
            var v = new float[6];
            for (int i = 0; i < v.Length; ++i)
                if (!float.TryParse(fields[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]) || float.IsNaN(v[i]) || float.IsInfinity(v[i]))
                    throw new InvalidOperationException("Invalid legacy engine particle coordinate: " + value.name + " = " + value.value);
            definition.Position = new Vector3(v[0], v[1], v[2]);
            definition.Direction = new Vector3(v[3], v[4], v[5]);
            if (definition.Direction.sqrMagnitude < 1e-12f)
                throw new InvalidOperationException("Zero legacy engine particle direction: " + value.name);
            return definition;
        }

        internal static ConfigNode CreateEffect(Definition definition, string transformName)
        {
            var node = new ConfigNode(definition.Audio ? "AUDIO" : "PREFAB_PARTICLE");
            if (definition.Audio)
            {
                node.AddValue("channel", "Ship");
                node.AddValue("clip", definition.Asset);
                node.AddValue("loop", definition.Continuous ? "true" : "false");
                if (definition.Continuous)
                {
                    node.AddValue("volume", "0.0 0.0"); node.AddValue("volume", "1.0 1.0");
                    node.AddValue("pitch", "0.0 0.5"); node.AddValue("pitch", "1.0 1.0");
                }
                else { node.AddValue("volume", "1.0"); node.AddValue("pitch", "1.0"); }
            }
            else
            {
                node.AddValue("prefabName", definition.Asset);
                node.AddValue("transformName", transformName);
                if (definition.Continuous)
                {
                    node.AddValue("emission", "0.0 0.0"); node.AddValue("emission", "1.0 1.0");
                    node.AddValue("speed", "0.0 0.0"); node.AddValue("speed", "1.0 1.0");
                }
                else node.AddValue("oneShot", "true");
            }
            return node;
        }
    }
}
