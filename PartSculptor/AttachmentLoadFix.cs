// Restore stack connections after KSP reconstructs an editor craft at prefab
// node positions, before the saved PartSculptor node offsets are available.
// Editor recovery is separate from the narrowly scoped flight pre-joint repair.
using System;
using System.Collections.Generic;
using System.Globalization;

using UnityEngine;

using static PartSculptor.RegisterToolbar;

namespace PartSculptor
{
    internal sealed class AttachmentLoadFix
    {
        private const string SurfaceSaveNode = "PARTSCULPTOR_SURFACE_CONTACT";
        private bool hasSurfaceContact;
        private uint surfaceParentId;
        private Vector3 surfaceContact;
        private const string SaveNode = "PARTSCULPTOR_STACK_GAP";
        private const float PositionEpsilon = 0.002f;
        private const int StartupDelayFrames = 10;
        // B9 and other switchers can rewrite nodes after OnStartFinished and
        // after the first editor placement pass. Watch only during craft load.
        private const int RecoveryWatchFrames = 150;
        private const int ReadyTimeoutFrames = 90;
        private static int scheduledFrame = -1;
        private static int latestScheduleFrame = -1;
        private static int lastPartsCount = -1;
        private static int stableSinceFrame = -1;
        private static int lastPollFrame = -1;
        private static bool recoveryStarted;
        private static readonly HashSet<Part> loggedJoins = new HashSet<Part>();
        private static void JoinDiagnostic(Part child, string message)
        {
            if (ScaleDebug.Enabled && loggedJoins.Add(child))
            {
                ScaleDebug.Info(child, "load attach diagnostic", message);
            }
        }
        private static string DescribeNodes(Part part)
        {
            List<string> items = new List<string>();
            foreach (var n in part.attachNodes)
            {
                if (n != null)
                {
                    items.Add(n.id + ":local=" + ScaleDebug.Format(n.position) +
                    ":world=" + ScaleDebug.Format(part.transform.TransformPoint(n.position)) +
                    ":peer=" + (n.attachedPart == null ? "none" : n.attachedPart.name + "#" + n.attachedPart.GetInstanceID()));
                }
            }

            return string.Join("; ", items.ToArray());
        }
        private static readonly HashSet<Part> initialParts = new HashSet<Part>();
        private static readonly Dictionary<Part, Part> initialParents = new Dictionary<Part, Part>();

        // A gap is saved in the owning module's LOCAL coordinates, rather
        // than in world coordinates, so rotated craft can be reloaded safely.
        private readonly Dictionary<string, Vector3> savedGaps =
            new Dictionary<string, Vector3>(StringComparer.Ordinal);

        private static string Key(string relation, string ownNode, string peerNode)
        {
            return relation + "\u001f" + ownNode + "\u001f" + peerNode;
        }

        internal void Load(ConfigNode node)
        {
            savedGaps.Clear();
            hasSurfaceContact = false;
            if (node == null)
            {
                return;
            }

            var contact = node.GetNode(SurfaceSaveNode);
            float sx, sy, sz;
            if (contact != null && uint.TryParse(contact.GetValue("parentId"), out surfaceParentId) &&
                ReadFloat(contact, "x", out sx) && ReadFloat(contact, "y", out sy) && ReadFloat(contact, "z", out sz))
            {
                surfaceContact = new Vector3(sx, sy, sz);
                hasSurfaceContact = true;
            }
            foreach (var record in node.GetNodes(SaveNode))
            {
                string relation = record.GetValue("relation");
                string ownNode = record.GetValue("ownNode");
                string peerNode = record.GetValue("peerNode");
                float x, y, z;
                if ((relation != "parent" && relation != "child") ||
                    string.IsNullOrEmpty(ownNode) || string.IsNullOrEmpty(peerNode) ||
                    !ReadFloat(record, "x", out x) ||
                    !ReadFloat(record, "y", out y) ||
                    !ReadFloat(record, "z", out z))
                {
                    continue;
                }

                savedGaps[Key(relation, ownNode, peerNode)] = new Vector3(x, y, z);
            }
        }

        private static bool ReadFloat(ConfigNode record, string key, out float value)
        {
            return float.TryParse(record.GetValue(key), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value) &&
                !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static void WriteGap(ConfigNode node, string relation, string ownNode,
            string peerNode, Vector3 gap)
        {
            var record = node.AddNode(SaveNode);
            record.AddValue("relation", relation);
            record.AddValue("ownNode", ownNode);
            record.AddValue("peerNode", peerNode);
            record.AddValue("x", gap.x.ToString("R", CultureInfo.InvariantCulture));
            record.AddValue("y", gap.y.ToString("R", CultureInfo.InvariantCulture));
            record.AddValue("z", gap.z.ToString("R", CultureInfo.InvariantCulture));
        }

        internal void Save(ConfigNode node, Part owner, bool initialized)
        {
            if (node == null)
            {
                return;
            }

            SaveSurfaceContact(node, owner, initialized);
            // A part can be saved before initialization. Keep the previously
            // loaded gaps then, rather than serializing incomplete connections.
            if (initialized && owner != null)
            {
                Dictionary<string, Vector3> current = new Dictionary<string, Vector3>(StringComparer.Ordinal);
                AttachNode childNode, parentNode;
                if (owner.parent != null &&
                    (TryConnection(owner, owner.parent, out childNode, out parentNode) ||
                     TrySavedConnection("parent", owner, owner.parent,
                         out childNode, out parentNode)))
                {
                    CaptureGap(current, "parent", owner, owner, owner.parent, childNode, parentNode);
                }
                foreach (var child in owner.children)
                {
                    if (child == null ||
                        !(TryConnection(child, owner, out childNode, out parentNode) ||
                          TrySavedConnection("child", owner, child,
                              out parentNode, out childNode)))
                    {
                        continue;
                    }

                    CaptureGap(current, "child", owner, child, owner, childNode, parentNode);
                }
                savedGaps.Clear();
                foreach (var entry in current)
                {
                    savedGaps[entry.Key] = entry.Value;
                }
            }
            node.RemoveNodes(SaveNode);
            foreach (var entry in savedGaps)
            {
                string[] fields = entry.Key.Split('\u001f');
                if (fields.Length == 3)
                {
                    WriteGap(node, fields[0], fields[1], fields[2], entry.Value);
                }
            }
        }

        // Surface attachments have only a child node. Persist its actual contact
        // in the parent's local coordinates, including deliberate editor offsets.
        private static bool IsSurfaceJoin(Part child, Part parent)
        {
            if (child == null || parent == null || child.srfAttachNode == null ||
                child.srfAttachNode.attachedPart != parent)
            {
                return false;
            }

            foreach (var n in parent.attachNodes)
            {
                if (n != null && n.attachedPart == child)
                {
                    return false;
                }
            }

            foreach (var n in child.attachNodes)
            {
                if (n != null && n.attachedPart == parent)
                {
                    return false;
                }
            }

            return true;
        }

        private void SaveSurfaceContact(ConfigNode node, Part owner, bool initialized)
        {
            // Never capture a flight pose or an incomplete editor reload.
            if (initialized && owner != null && HighLogic.LoadedSceneIsEditor && scheduledFrame < 0)
            {
                hasSurfaceContact = false;
                if (IsSurfaceJoin(owner, owner.parent))
                {
                    surfaceParentId = owner.parent.craftID;
                    surfaceContact = owner.parent.transform.InverseTransformPoint(
                        owner.transform.TransformPoint(owner.srfAttachNode.position));
                    hasSurfaceContact = FiniteVector(surfaceContact);
                    if (hasSurfaceContact)
                    {
                        ScaleDebug.Info(owner, "save attach diagnostic", "surface contact=" + ScaleDebug.Format(surfaceContact));
                    }
                }
            }
            node.RemoveNodes(SurfaceSaveNode);
            if (!hasSurfaceContact)
            {
                return;
            }

            var record = node.AddNode(SurfaceSaveNode);
            record.AddValue("parentId", surfaceParentId.ToString(CultureInfo.InvariantCulture));
            record.AddValue("x", surfaceContact.x.ToString("R", CultureInfo.InvariantCulture));
            record.AddValue("y", surfaceContact.y.ToString("R", CultureInfo.InvariantCulture));
            record.AddValue("z", surfaceContact.z.ToString("R", CultureInfo.InvariantCulture));
        }

        private static void RestoreSurfaceJoin(Part child, Part parent, ModulePartSculptor childModule)
        {
            var fix = childModule?.AttachmentFix;
            if (fix == null || !fix.hasSurfaceContact || fix.surfaceParentId != parent.craftID)
            {
                JoinDiagnostic(child, "surface connection has no matching saved contact; parent=" + parent.name);
                return;
            }
            var expected = parent.transform.TransformPoint(fix.surfaceContact);
            var actual = child.transform.TransformPoint(child.srfAttachNode.position);
            var delta = expected - actual;
            JoinDiagnostic(child, "surface connection; parent=" + parent.name +
                "; expected=" + ScaleDebug.Format(expected) + "; actual=" + ScaleDebug.Format(actual) +
                "; correction=" + ScaleDebug.Format(delta));
            if (!FiniteVector(delta) || delta.sqrMagnitude < PositionEpsilon * PositionEpsilon)
            {
                return;
            }

            var oldPosition = child.transform.position;
            MoveSubtree(child, delta, null, new HashSet<Part>());
            ScaleDebug.Change(child, "load attach", "surface position", oldPosition, child.transform.position,
                "parent=" + parent.name);
        }

        private void CaptureGap(Dictionary<string, Vector3> current, string relation,
            Part owner, Part child, Part parent, AttachNode childNode, AttachNode parentNode)
        {
            string key = relation == "parent" ? Key(relation, childNode.id, parentNode.id) :
                Key(relation, parentNode.id, childNode.id);
            // Refresh both ends before measuring: the probe may be saved
            // before its parent rotor's OnSave callback is called.
            if (HighLogic.LoadedSceneIsEditor &&
                !RefreshServoJoin(child, parent, childNode, parentNode))
            {
                Vector3 previousGap;
                if (savedGaps.TryGetValue(key, out previousGap))
                {
                    current[key] = previousGap;
                }

                return; // never persist a transient/unresolved servo pose
            }
            var worldGap = child.transform.TransformPoint(childNode.position) -
                parent.transform.TransformPoint(parentNode.position);
            current[key] = owner.transform.InverseTransformVector(worldGap);
            if (ScaleDebug.Enabled)
            {
                ScaleDebug.Info(owner, "save attach diagnostic", "scene=" + HighLogic.LoadedScene +
                    "; relation=" + relation + "; child=" + child.name + "#" + child.GetInstanceID() +
                    "; parent=" + parent.name + "#" + parent.GetInstanceID() +
                    "; nodes=" + childNode.id + "/" + parentNode.id +
                    "; world gap=" + ScaleDebug.Format(worldGap) +
                    "; saved local gap=" + ScaleDebug.Format(current[key]));
            }
        }

        private static bool RefreshServoJoin(Part child, Part parent, AttachNode childNode, AttachNode parentNode)
        {
            var parentModule = parent.FindModuleImplementing<ModulePartSculptor>();
            var childModule = child.FindModuleImplementing<ModulePartSculptor>();
            return (parentModule == null || parentModule.RefreshServoJoinForLoad(parentNode)) &&
                (childModule == null || childModule.RefreshServoJoinForLoad(childNode));
        }

        // Log both ends before creation and once after module startup.
        // No transform or joint writes are allowed in this diagnostic path.
        internal static void LogFlightServoJoin(Part child, Part parent)
        {
            LogFlightServoJoin(child, parent, "pre-joint");
        }

        internal static void LogFlightServoJoin(Part child, Part parent, string phase)
        {
            if (!ScaleDebug.Enabled || child == null || parent == null)
            {
                return;
            }

            var c = child.FindModuleImplementing<ModulePartSculptor>();
            var p = parent.FindModuleImplementing<ModulePartSculptor>();
            if ((c == null || !c.NeedsStockServoRecovery) &&
                (p == null || !p.NeedsStockServoRecovery))
            {
                return;
            }

            AttachNode childNode, parentNode;
            if (!TryConnection(child, parent, out childNode, out parentNode))
            {
                ScaleDebug.Info(child, "robotics", "flight chain join unresolved; parent=" + parent.name);
                return;
            }
            var gap = child.transform.TransformPoint(childNode.position) -
                parent.transform.TransformPoint(parentNode.position);
            ScaleDebug.Info(child, "robotics", "flight chain join; phase=" + phase + "; parent=" + parent.name +
                "; child node=" + childNode.id + "; parent node=" + parentNode.id +
                "; world gap=" + ScaleDebug.Format(gap) +
                "; attach joint=" + (child.attachJoint != null) +
                "; packed=" + (child.vessel != null && child.vessel.packed));
        }

        internal bool FindSavedGap(string relation, string ownNode, string peerNode,
            Part owner, out Vector3 worldGap)
        {
            Vector3 local;
            if (owner != null && savedGaps.TryGetValue(Key(relation, ownNode, peerNode), out local))
            {
                worldGap = owner.transform.TransformVector(local);
                return true;
            }
            worldGap = Vector3.zero;
            return false;
        }

        // Flight-only, called by the CHILD's OnStartBeforePartAttachJoint.
        // The editor already restores these offsets; merely changing a node
        // in flight does not place the child at that node. Use the persisted
        // editor gap, not a gap measured from the temporarily misplaced child.
        internal static void RestoreFlightServoChildBeforeJoint(Part child, Part parent)
        {
            if (!HighLogic.LoadedSceneIsFlight || child == null || parent == null ||
                child.parent != parent || child.vessel == null || child.vessel != parent.vessel)
            {
                return;
            }

            var p = parent.FindModuleImplementing<ModulePartSculptor>();
            var c = child.FindModuleImplementing<ModulePartSculptor>();
            if (p == null || !p.NeedsStockServoRecovery)
            {
                return;
            }

            if (c == null || !c.FlightPlainChildReady)
            {
                FlightSkip(child, "child has independent geometry or is a servo");
                return;
            }
            AttachNode childNode, parentNode;
            // Prefer persisted IDs, but reject stale/ambiguous links. Do not
            // infer a stack join for a surface-attached child.
            AttachNode own, peer;
            if (c.AttachmentFix.TrySavedConnection("parent", child, parent, out own, out peer))
            {
                childNode = own;
                parentNode = peer;
            }
            else if (p.AttachmentFix.TrySavedConnection("child", parent, child, out own, out peer))
            {
                childNode = peer;
                parentNode = own;
            }
            else if (!TryConnection(child, parent, out childNode, out parentNode))
            {
                FlightSkip(child, "stack connection unresolved");
                return;
            }
            if ((child.srfAttachNode != null && child.srfAttachNode.attachedPart == parent) ||
                (childNode.attachedPart != parent && parentNode.attachedPart != child))
            {
                FlightSkip(child, "stack connection not confirmed");
                return;
            }
            if (!p.FlightServoNodeReady(parentNode))
            {
                FlightSkip(child, "parent servo node not restored");
                return;
            }
            Vector3 intendedGap;
            if (!c.AttachmentFix.FindSavedGap("parent", childNode.id, parentNode.id, child, out intendedGap) &&
                !p.AttachmentFix.FindSavedGap("child", parentNode.id, childNode.id, parent, out intendedGap))
            {
                FlightSkip(child, "no saved editor gap; resave craft in VAB");
                return;
            }
            var actual = child.transform.TransformPoint(childNode.position);
            var expected = parent.transform.TransformPoint(parentNode.position) + intendedGap;
            var delta = expected - actual;
            if (!FiniteVector(delta))
            {
                FlightSkip(child, "invalid gap");
                return;
            }
            if (delta.sqrMagnitude < PositionEpsilon * PositionEpsilon)
            {
                ScaleDebug.Info(child, "robotics", "flight pre-joint placement already aligned");
                return;
            }
            var root = child.vessel.rootPart;
            HashSet<Part> subtree = new HashSet<Part>();
            if (root == null || !CollectUnboundFlightSubtree(child, child.vessel, subtree))
            {
                FlightSkip(child, "subtree contains active physics, a servo, or an existing joint");
                return;
            }
            // orgPos is a saved root-relative neutral position, not always
            // the current articulated world pose. Correct it only where it
            // agrees with the old live position. If already correct (or the
            // servo is posed away from neutral), never add the error twice.
            var originalDelta = root.transform.InverseTransformVector(delta);
            if (!FiniteVector(originalDelta))
            {
                FlightSkip(child, "invalid root-space gap");
                return;
            }
            List<Part> neutralPositions = new List<Part>();
            foreach (var member in subtree)
            {
                if ((root.transform.InverseTransformPoint(member.transform.position) - member.orgPos)
                    .sqrMagnitude < PositionEpsilon * PositionEpsilon)
                {
                    neutralPositions.Add(member);
                }
            }

            MoveSubtree(child, delta, null, new HashSet<Part>());
            foreach (var member in neutralPositions)
            {
                member.orgPos += originalDelta;
            }
            // KSP creates the joint immediately after this callback. Make
            // the corrected transform visible to PhysX before that happens.
            Physics.SyncTransforms();
            ScaleDebug.Info(child, "robotics", "flight pre-joint placement corrected; parent=" + parent.name +
                "; delta=" + ScaleDebug.Format(delta) + "; saved gap=" + ScaleDebug.Format(intendedGap) +
                "; neutral positions updated=" + neutralPositions.Count +
                "; residual=" + ScaleDebug.Format(child.transform.TransformPoint(childNode.position) - expected));
        }

        private static bool FiniteVector(Vector3 v)
        {
            return !float.IsNaN(v.x) && !float.IsInfinity(v.x) &&
                !float.IsNaN(v.y) && !float.IsInfinity(v.y) &&
                !float.IsNaN(v.z) && !float.IsInfinity(v.z);
        }

        private static void FlightSkip(Part child, string reason)
        {
            ScaleDebug.Info(child, "robotics", "flight pre-joint placement skipped: " + reason);
        }

        // All-or-nothing preflight. Never translate a detached servo body,
        // an already bound joint or launch clamp. An unbound dynamic body may
        // be placed during initial flight loading, before FlightGlobals.ready;
        // never move such a body on a running, unpacked vessel.
        private static bool CollectUnboundFlightSubtree(Part member, Vessel vessel, HashSet<Part> found)
        {
            if (member == null || member.vessel != vessel || !found.Add(member) ||
                member.attachJoint != null || member.PermanentGroundContact)
            {
                return false;
            }

            var m = member.FindModuleImplementing<ModulePartSculptor>();
            if (m == null || m.IsStockServoPart)
            {
                return false;
            }

            foreach (var body in member.GetComponentsInChildren<Rigidbody>(true))
            {
                if (body != null && !body.isKinematic && !vessel.packed && !member.packed && FlightGlobals.ready)
                {
                    return false;
                }
            }
            // A separate Unity joint may have been built by another module.
            if (member.GetComponentsInChildren<Joint>(true).Length != 0)
            {
                return false;
            }

            foreach (var next in member.children)
            {
                if (!CollectUnboundFlightSubtree(next, vessel, found))
                {
                    return false;
                }
            }

            return true;
        }

        // KSP sometimes reconstructs the child->parent relationship before
        // both AttachNode.attachedPart references are populated. The saved
        // connection IDs are unambiguous for the owning part, and allow a
        // post-load recovery without guessing by nearest visual node.
        internal bool TrySavedConnection(string relation, Part owner, Part peer,
            out AttachNode ownNode, out AttachNode peerNode)
        {
            ownNode = null;
            peerNode = null;
            if (owner == null || peer == null)
            {
                return false;
            }

            foreach (var entry in savedGaps)
            {
                string[] ids = entry.Key.Split('\u001f');
                if (ids.Length != 3 || ids[0] != relation)
                {
                    continue;
                }

                var own = FindStackNode(owner, ids[1]);
                var other = FindStackNode(peer, ids[2]);
                if (own == null || other == null ||
                    (own.attachedPart != null && own.attachedPart != peer) ||
                    (other.attachedPart != null && other.attachedPart != owner))
                {
                    continue;
                }

                if (ownNode != null)
                {
                    return false; // ambiguous saved records
                }

                ownNode = own;
                peerNode = other;
            }
            return ownNode != null;
        }

        private static AttachNode FindStackNode(Part owner, string id)
        {
            if (owner == null || string.IsNullOrEmpty(id))
            {
                return null;
            }

            foreach (var node in owner.attachNodes)
            {
                if (node != null && string.Equals(node.id, id, StringComparison.Ordinal))
                {
                    return node;
                }
            }

            return null;
        }

        internal static void Schedule()
        {
            if (!HighLogic.LoadedSceneIsEditor)
            {
                return;
            }
            // A number of PartModules schedule the same newly loaded craft.
            // The latest schedule is used, but a completed recovery can never
            // be restarted by a normal editor scale or B9 subtype change.
            loggedJoins.Clear();
            latestScheduleFrame = Time.frameCount;
            scheduledFrame = Time.frameCount + StartupDelayFrames;
            lastPartsCount = -1;
            stableSinceFrame = -1;
            lastPollFrame = -1;
            recoveryStarted = false;
            initialParts.Clear();
            initialParents.Clear();
        }

        internal static void Poll()
        {
            if (scheduledFrame < 0 || !HighLogic.LoadedSceneIsEditor ||
                Time.frameCount < scheduledFrame || lastPollFrame == Time.frameCount)
            {
                return;
            }

            lastPollFrame = Time.frameCount;
            // Do not fight a user's placement/offset operation during the
            // bounded startup retry window.
            if (recoveryStarted && (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) ||
                Input.GetMouseButton(0) || Input.GetMouseButton(1)))
            {
                StopRecovery("editor interaction or topology change");
                return;
            }
            var ship = EditorLogic.fetch?.ship;
            if (ship == null || ship.parts == null || ship.parts.Count == 0)
            {
                return;
            }

            if (ship.parts.Count != lastPartsCount)
            {
                // After recovery begins, a part-count change means the user is
                // editing the craft, not KSP finishing its initial load.
                if (recoveryStarted)
                {
                    StopRecovery("editor interaction or topology change");
                    return;
                }
                lastPartsCount = ship.parts.Count;
                stableSinceFrame = Time.frameCount;
                return;
            }
            if (Time.frameCount - stableSinceFrame < 2)
            {
                return;
            }
            // A same-count replacement or reparenting is also an edit.
            if (recoveryStarted)
            {
                foreach (var p in ship.parts)
                {
                    Part originalParent;
                    if (p == null || !initialParents.TryGetValue(p, out originalParent) ||
                        p.parent != originalParent)
                    {
                        StopRecovery("editor interaction or topology change");
                        return;
                    }
                }
            }

            foreach (var p in ship.parts)
            {
                var m = p?.FindModuleImplementing<ModulePartSculptor>();
                if (m != null && !m.AttachmentReady &&
                    Time.frameCount - latestScheduleFrame < ReadyTimeoutFrames)
                {
                    return;
                }
            }
            try
            {
                if (!recoveryStarted)
                {
                    initialParts.Clear();
                    foreach (var p in ship.parts)
                    {
                        if (p != null)
                        {
                            initialParts.Add(p);
                            initialParents[p] = p.parent;
                        }
                    }

                    recoveryStarted = true;
                    ScaleDebug.Write("[load attach diagnostic] recovery started; frame=" + Time.frameCount + "; parts=" + initialParts.Count);
                }
                HashSet<Part> visited = new HashSet<Part>();
                foreach (var p in ship.parts)
                {
                    if (p != null && p.parent == null)
                    {
                        RestoreSubtree(p, visited);
                    }
                }
            }
            catch (Exception e)
            {
                Log.Error("Post-load attachment alignment failed: " + e);
                StopRecovery("exception");
                return;
            }
            // Keep a bounded join watcher. KSP can restore prefab spacing
            // after scaled node coordinates have settled (notably on revert).
            // Check the actual relative gap until the startup window closes.
            if (Time.frameCount - latestScheduleFrame >= RecoveryWatchFrames)
            {
                StopRecovery("watch timeout");
            }
        }

        private static void StopRecovery(string reason)
        {
            ScaleDebug.Write("[load attach diagnostic] recovery stopped; frame=" + Time.frameCount + "; reason=" + reason);
            scheduledFrame = -1;
            recoveryStarted = false;
            initialParts.Clear();
            initialParents.Clear();
        }

        // KSP's node.attachedPart is the authority. Skipping surface attachments
        // avoids breaking off-axis radial placement or intentionally offset parts.
        internal static bool TryConnection(Part child, Part parent, out AttachNode source, out AttachNode destination)
        {
            source = null;
            destination = null;
            if (child == null || parent == null)
            {
                return false;
            }

            foreach (var node in child.attachNodes)
            {
                if (node != null && node.attachedPart == parent && !string.IsNullOrEmpty(node.id))
                {
                    source = node;
                    break;
                }
            }

            if (source == null)
            {
                // One-sided parent link: B9 may have recreated the child's
                // stack-node object without repopulating attachedPart yet.
                // Only accept an unambiguous opposite-facing child node.
                AttachNode linkedParent = null;
                foreach (var node in parent.attachNodes)
                {
                    if (node != null && node.attachedPart == child)
                    {
                        if (linkedParent != null)
                        {
                            return false;
                        }

                        linkedParent = node;
                    }
                }

                if (linkedParent == null)
                {
                    return false;
                }

                AttachNode match = null;
                foreach (var node in child.attachNodes)
                {
                    if (node == null || node.attachedPart != null ||
                        string.IsNullOrEmpty(node.id) ||
                        !OppositeNodeNormals(child, node, parent, linkedParent))
                    {
                        continue;
                    }

                    if (match != null)
                    {
                        return false;
                    }

                    match = node;
                }
                if (match == null)
                {
                    return false;
                }

                source = match;
                destination = linkedParent;
                return true;
            }
            float closest = float.MaxValue;
            var childWorld = child.transform.TransformPoint(source.position);
            foreach (var node in parent.attachNodes)
            {
                if (node == null || node.attachedPart != child || string.IsNullOrEmpty(node.id))
                {
                    continue;
                }

                float distance = (parent.transform.TransformPoint(node.position) - childWorld).sqrMagnitude;
                if (distance < closest)
                {
                    closest = distance;
                    destination = node;
                }
            }
            if (destination != null)
            {
                return true;
            }
            // One-sided child link: prefer a unique opposite-facing free
            // parent node. Never guess between multiple compatible nodes.
            AttachNode unlinked = null;
            foreach (var node in parent.attachNodes)
            {
                if (node == null || node.attachedPart != null ||
                    string.IsNullOrEmpty(node.id) ||
                    !OppositeNodeNormals(child, source, parent, node))
                {
                    continue;
                }

                if (unlinked != null)
                {
                    return false;
                }

                unlinked = node;
            }
            destination = unlinked;
            return destination != null;
        }

        private static bool OppositeNodeNormals(Part child, AttachNode childNode,
            Part parent, AttachNode parentNode)
        {
            var childNormal = child.transform.TransformDirection(childNode.orientation);
            var parentNormal = parent.transform.TransformDirection(parentNode.orientation);
            return childNormal.sqrMagnitude >= 1e-8f && parentNormal.sqrMagnitude >= 1e-8f && Vector3.Dot(childNormal.normalized, parentNormal.normalized) < -0.8f;
        }

        private static void RestoreSubtree(Part parent, HashSet<Part> visited)
        {
            if (parent == null || !visited.Add(parent))
            {
                return;
            }

            foreach (var child in parent.children)
            {
                if (child == null || !initialParts.Contains(child))
                {
                    continue;
                }

                RestoreConnection(child, parent);
                RestoreSubtree(child, visited); // top-down; child nodes are now final
            }
        }

        private static void RestoreConnection(Part child, Part parent)
        {
            var childModule = child.FindModuleImplementing<ModulePartSculptor>();
            var parentModule = parent.FindModuleImplementing<ModulePartSculptor>();
            bool servoJoin = (childModule != null && childModule.NeedsStockServoRecovery) ||
                (parentModule != null && parentModule.NeedsStockServoRecovery);
            bool relevant = servoJoin || (childModule != null && childModule.HasStretchedGeometry) ||
                (parentModule != null && parentModule.HasStretchedGeometry);
            if (!relevant)
            {
                JoinDiagnostic(child, "not relevant; parent=" + parent.name + "#" + parent.GetInstanceID() +
                    "; child module=" + (childModule != null) + "; parent module=" + (parentModule != null));
                return;
            }
            if (IsSurfaceJoin(child, parent))
            {
                if (!servoJoin)
                {
                    RestoreSurfaceJoin(child, parent, childModule);
                }

                return;
            }
            AttachNode childNode, parentNode;
            if (!TryConnection(child, parent, out childNode, out parentNode))
            {
                // KSP/B9 can restore reciprocal AttachNode.attachedPart links
                // later than the parent tree. Prefer the persisted IDs over
                // guessing which node on a multi-node adapter is connected.
                AttachNode own, peer;
                if (childModule != null && childModule.AttachmentFix.TrySavedConnection(
                    "parent", child, parent, out own, out peer))
                {
                    childNode = own;
                    parentNode = peer;
                }
                else if (parentModule != null && parentModule.AttachmentFix.TrySavedConnection(
                    "child", parent, child, out own, out peer))
                {
                    childNode = peer;
                    parentNode = own;
                }
                else
                {
                    JoinDiagnostic(child, "unresolved connection; parent=" + parent.name + "#" + parent.GetInstanceID() +
                        "; child nodes=" + DescribeNodes(child) + "; parent nodes=" + DescribeNodes(parent));
                    return;
                }
            }

            // A preceding joint may have translated the rotor subtree.
            // Refresh the actual moving-node pose before measuring this join.
            if (servoJoin && !RefreshServoJoin(child, parent, childNode, parentNode))
            {
                return;
            }
            // Local node equality is not sufficient: stock editor placement
            // can move either part without touching its scaled AttachNodes.
            // Recompute the residual on every bounded recovery pass. A whole
            // craft translation cancels out and aligned joins are no-ops.
            var intendedGap = Vector3.zero;
            bool saved = childModule != null && childModule.AttachmentFix.FindSavedGap(
                "parent", childNode.id, parentNode.id, child, out intendedGap);
            if (!saved)
            {
                saved = parentModule != null && parentModule.AttachmentFix.FindSavedGap(
                    "child", parentNode.id, childNode.id, parent, out intendedGap);
            }
            // Older 0.0.4.35 craft files have no gap record. Their stack nodes
            // were aligned during the edit, so zero is the safe legacy default.
            if (!saved)
            {
                intendedGap = Vector3.zero;
            }

            var actual = child.transform.TransformPoint(childNode.position);
            var expected = parent.transform.TransformPoint(parentNode.position) + intendedGap;
            Vector3 delta = new Vector3(
                (float)ScaleMath.AttachmentCorrection(expected.x, actual.x),
                (float)ScaleMath.AttachmentCorrection(expected.y, actual.y),
                (float)ScaleMath.AttachmentCorrection(expected.z, actual.z));
            if (ScaleDebug.Enabled && !loggedJoins.Contains(child))
            {
                JoinDiagnostic(child, "resolved; parent=" + parent.name + "#" + parent.GetInstanceID() +
                    "; nodes=" + childNode.id + "/" + parentNode.id +
                    "; child local=" + ScaleDebug.Format(childNode.position) +
                    "; parent local=" + ScaleDebug.Format(parentNode.position) +
                    "; child world=" + ScaleDebug.Format(actual) +
                    "; parent world=" + ScaleDebug.Format(parent.transform.TransformPoint(parentNode.position)) +
                    "; saved=" + saved + "; intended gap=" + ScaleDebug.Format(intendedGap) +
                    "; actual gap=" + ScaleDebug.Format(actual - parent.transform.TransformPoint(parentNode.position)) +
                    "; correction=" + ScaleDebug.Format(delta));
            }

            if (!FiniteVector(delta) || delta.sqrMagnitude < PositionEpsilon * PositionEpsilon)
            {
                return;
            }

            var oldPosition = child.transform.position;
            MoveSubtree(child, delta, null, new HashSet<Part>());
            ScaleDebug.Change(child, "load attach", "stack position", oldPosition,
                child.transform.position, "parent=" + parent.name +
                "; child node=" + childNode.id + "; parent node=" + parentNode.id +
                "; saved offset=" + saved + "; servo chain=" + servoJoin);
        }

        // Some KSP constructs Unity-parent the connected parts, others do not.
        // Move the entire subassembly exactly once, without moving twice when
        // the parent's Transform already carries descendants along.
        private static void MoveSubtree(Part part, Vector3 delta, Transform movedAncestor,
            HashSet<Part> visited)
        {
            if (part == null || !visited.Add(part))
            {
                return;
            }

            if (movedAncestor == null || !part.transform.IsChildOf(movedAncestor))
            {
                part.transform.position += delta;
                movedAncestor = part.transform;
            }
            foreach (var child in part.children)
            {
                MoveSubtree(child, delta, movedAncestor, visited);
            }
        }
    }
}
