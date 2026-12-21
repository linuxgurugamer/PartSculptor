using System;
using System.Collections.Generic;
using System.Globalization;

using UnityEngine;

namespace PartSculptor
{
    // Sample on the existing editor refresh interval and at action boundaries.
    // Reuse the two buffers and compare values directly, without serializing
    // modules, reading mesh vertices, or touching Transform.hasChanged.
    internal sealed class WeldLiveState
    {
        private readonly List<long> values = new List<long>();
        private readonly List<string> names = new List<string>();

        internal bool Matches(WeldLiveState other)
        {
            if (other == null || values.Count != other.values.Count || names.Count != other.names.Count)
            {
                return false;
            }

            for (int i = 0; i < values.Count; i++)
            {
                if (values[i] != other.values[i])
                {
                    return false;
                }
            }

            for (int i = 0; i < names.Count; i++)
            {
                if (names[i] != other.names[i])
                {
                    return false;
                }
            }

            return true;
        }

        private void Identity(UnityEngine.Object item)
        {
            values.Add(item == null ? 0 : item.GetInstanceID());
        }
        private void Number(double value)
        {
            values.Add(BitConverter.DoubleToInt64Bits(value));
        }
        private void Vector(Vector3 v)
        {
            Number(v.x);
            Number(v.y);
            Number(v.z);
        }

        private void Pose(Transform node)
        {
            Vector(node.localPosition);
            Vector(node.localScale);
            var q = node.localRotation;
            Number(q.x);
            Number(q.y);
            Number(q.z);
            Number(q.w);
        }

        private void Model(Transform node)
        {
            Identity(node);
            if (node == null || node.GetComponent<Part>() != null)
            {
                return;
            }

            names.Add(node.name);
            values.Add(node.gameObject.activeSelf ? 1 : 0);
            Pose(node);
            var renderer = node.GetComponent<Renderer>();
            values.Add(renderer == null ? -1 : renderer.enabled ? 1 : 0);
            var filter = node.GetComponent<MeshFilter>();
            Identity(filter?.sharedMesh);
            SkinnedMeshRenderer skin = renderer as SkinnedMeshRenderer;
            Identity(skin?.sharedMesh);
            int children = node.childCount;
            values.Add(children);
            for (int i = 0; i < children; i++)
            {
                Model(node.GetChild(i));
            }
        }

        private void Attachment(AttachNode node)
        {
            values.Add(node == null ? 0 : 1);
            if (node == null)
            {
                return;
            }

            names.Add(node.id);
            Identity(node.attachedPart);
            Vector(node.position);
            Vector(node.orientation);
            values.Add(node.size);
        }

        private void Module(PartModule module)
        {
            Identity(module);
            if (module == null)
            {
                return;
            }

            names.Add(module.moduleName);
            values.Add(module.isEnabled ? 1 : 0);
            ModulePartSculptor sculptor = module as ModulePartSculptor;
            if (sculptor != null)
            {
                Vector(sculptor.GizmoScale);
            }

            ModuleDeployablePart deployable = module as ModuleDeployablePart;
            if (deployable != null)
            {
                values.Add((int)deployable.deployState);
            }

            ModuleDeployableSolarPanel solar = module as ModuleDeployableSolarPanel;
            if (solar != null && WeldRules.IsSolarController(solar))
            {
                values.Add(solar.isTracking ? 1 : 0);
                names.Add(solar.animationName);
                names.Add(solar.pivotName);
                names.Add(solar.raycastTransformName);
                names.Add(solar.secondaryTransformName);
            }
            ModuleInventoryPart inventory = module as ModuleInventoryPart;
            if (inventory != null && WeldRules.IsInventory(module.moduleName))
            {
                values.Add(inventory.InventorySlots);
                Number(inventory.packedVolumeLimit);
                Number(inventory.massLimit);
            }
            if (WeldRules.IsB9PartSwitch(module.moduleName))
            {
                names.Add(B9PartSwitchSupport.SelectedSubtype(module));
            }

            if (module is ModuleAnimateGeneric || WeldRules.IsVariant(module.moduleName))
            {
                try
                {
                    names.Add(module is ModuleAnimateGeneric
                        ? Convert.ToString(WeldedPartExporter.WeldB9Member(module, "animTime"), CultureInfo.InvariantCulture)
                        : WeldedPartExporter.WeldVariantName(module));
                }
                catch (Exception) { names.Add(null); } // A plugin getter may be unavailable during initialization.
            }
        }

        internal void Capture(WeldSession session)
        {
            values.Clear();
            names.Clear();
            Identity(session.ReferencePart);
            // Catch silent vessel reordering, reparenting and module changes even
            // on parts currently hidden from the selection list.
            var ship = EditorLogic.fetch?.ship;
            if (ship != null)
            {
                values.Add(ship.parts.Count);
                foreach (var part in ship.parts)
                {
                    Identity(part);
                    if (part == null)
                    {
                        continue;
                    }

                    Identity(part.parent);
                    names.Add(part.partInfo?.configFileFullName);
                    names.Add(part.partInfo?.title);
                    values.Add(part.children.Count);
                    if (part.Modules != null && !session.SelectedParts.Contains(part))
                    {
                        foreach (var module in part.Modules)
                        {
                            Identity(module);
                        }
                    }
                }
            }
            foreach (var part in session.Candidates)
            {
                Identity(part);
                if (part == null || !session.SelectedParts.Contains(part))
                {
                    continue;
                }

                Identity(part.parent);
                Identity(part.airlock);
                Pose(part.transform);
                Model(part.transform.Find("model"));
                Number(part.mass);
                Vector(part.CoMOffset);
                values.Add(part.CrewCapacity);
                if (part.attachNodes != null)
                {
                    foreach (var node in part.attachNodes)
                    {
                        Attachment(node);
                    }
                }

                Attachment(part.srfAttachNode);
                if (part.Modules != null)
                {
                    foreach (var module in part.Modules)
                    {
                        Module(module);
                    }
                }

                if (part.Resources != null)
                {
                    foreach (var resource in part.Resources)
                    {
                        if (resource == null || resource.info == null)
                        {
                            continue;
                        }

                        names.Add(resource.resourceName);
                        Number(resource.amount);
                        Number(resource.maxAmount);
                        values.Add(resource.flowState ? 1 : 0);
                    }
                }
            }
        }
    }
}
