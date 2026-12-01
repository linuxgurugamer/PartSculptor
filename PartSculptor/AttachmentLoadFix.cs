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
        const string SaveNode = "PARTSCULPTOR_STACK_GAP";
        const float PositionEpsilon = 0.002f;
        const int StartupDelayFrames = 10;
        // B9 and other switchers can rewrite nodes after OnStartFinished and
        // after the first editor placement pass. Watch only during craft load.
        const int RecoveryWatchFrames = 150;
        const int ReadyTimeoutFrames = 90;
        static int scheduledFrame = -1;
        static int latestScheduleFrame = -1;
        static int lastPartsCount = -1;
        static int stableSinceFrame = -1;
        static int lastPollFrame = -1;
        static bool recoveryStarted;
        static readonly HashSet<Part> initialParts = new HashSet<Part>();
        static readonly Dictionary<Part, ObservedJoin> observed =
            new Dictionary<Part, ObservedJoin>();

        sealed class ObservedJoin
        {
            internal AttachNode ChildNode, ParentNode;
            internal Vector3 ChildPosition, ParentPosition;
        }

        // A gap is saved in the owning module's LOCAL coordinates, rather
        // than in world coordinates, so rotated craft can be reloaded safely.
        readonly Dictionary<string, Vector3> savedGaps =
            new Dictionary<string, Vector3>(StringComparer.Ordinal);

        static string Key(string relation, string ownNode, string peerNode)
        {
            return relation + "\u001f" + ownNode + "\u001f" + peerNode;
        }

        internal void Load(ConfigNode node)
        {
            savedGaps.Clear();
            if (node == null) return;
            foreach (ConfigNode record in node.GetNodes(SaveNode))
            {
                string relation = record.GetValue("relation");
                string ownNode = record.GetValue("ownNode");
                string peerNode = record.GetValue("peerNode");
                float x, y, z;
                if ((relation != "parent" && relation != "child") ||
                    string.IsNullOrEmpty(ownNode) || string.IsNullOrEmpty(peerNode) ||
                    !ReadFloat(record, "x", out x) ||
                    !ReadFloat(record, "y", out y) ||
                    !ReadFloat(record, "z", out z)) continue;
                savedGaps[Key(relation, ownNode, peerNode)] = new Vector3(x, y, z);
            }
        }

        static bool ReadFloat(ConfigNode record, string key, out float value)
        {
            return float.TryParse(record.GetValue(key), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value) &&
                !float.IsNaN(value) && !float.IsInfinity(value);
        }

        static void WriteGap(ConfigNode node, string relation, string ownNode,
            string peerNode, Vector3 gap)
        {
            ConfigNode record = node.AddNode(SaveNode);
            record.AddValue("relation", relation);
            record.AddValue("ownNode", ownNode);
            record.AddValue("peerNode", peerNode);
            record.AddValue("x", gap.x.ToString("R", CultureInfo.InvariantCulture));
            record.AddValue("y", gap.y.ToString("R", CultureInfo.InvariantCulture));
            record.AddValue("z", gap.z.ToString("R", CultureInfo.InvariantCulture));
        }

        internal void Save(ConfigNode node, Part owner, bool initialized)
        {
            if (node == null) return;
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
                foreach (Part child in owner.children)
                {
                    if (child == null ||
                        !(TryConnection(child, owner, out childNode, out parentNode) ||
                          TrySavedConnection("child", owner, child,
                              out parentNode, out childNode)))
                        continue;
                    CaptureGap(current, "child", owner, child, owner, childNode, parentNode);
                }
                savedGaps.Clear();
                foreach (KeyValuePair<string, Vector3> entry in current)
                    savedGaps[entry.Key] = entry.Value;
            }
            node.RemoveNodes(SaveNode);
            foreach (KeyValuePair<string, Vector3> entry in savedGaps)
            {
                string[] fields = entry.Key.Split('\u001f');
                if (fields.Length == 3)
                    WriteGap(node, fields[0], fields[1], fields[2], entry.Value);
            }
        }

        void CaptureGap(Dictionary<string, Vector3> current, string relation,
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
                if (savedGaps.TryGetValue(key, out previousGap)) current[key] = previousGap;
                return; // never persist a transient/unresolved servo pose
            }
            Vector3 worldGap = child.transform.TransformPoint(childNode.position) -
                parent.transform.TransformPoint(parentNode.position);
            current[key] = owner.transform.InverseTransformVector(worldGap);
        }

        static bool RefreshServoJoin(Part child, Part parent, AttachNode childNode, AttachNode parentNode)
        {
            ModulePartSculptor parentModule = parent.FindModuleImplementing<ModulePartSculptor>();
            ModulePartSculptor childModule = child.FindModuleImplementing<ModulePartSculptor>();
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
            if (!ScaleDebug.Enabled || child == null || parent == null) return;
            ModulePartSculptor c = child.FindModuleImplementing<ModulePartSculptor>();
            ModulePartSculptor p = parent.FindModuleImplementing<ModulePartSculptor>();
            if ((c == null || !c.NeedsStockServoRecovery) &&
                (p == null || !p.NeedsStockServoRecovery)) return;
            AttachNode childNode, parentNode;
            if (!TryConnection(child, parent, out childNode, out parentNode))
            {
                ScaleDebug.Info(child, "robotics", "flight chain join unresolved; parent=" + parent.name);
                return;
            }
            Vector3 gap = child.transform.TransformPoint(childNode.position) -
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
                return;
            ModulePartSculptor p = parent.FindModuleImplementing<ModulePartSculptor>();
            ModulePartSculptor c = child.FindModuleImplementing<ModulePartSculptor>();
            if (p == null || !p.NeedsStockServoRecovery) return;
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
            { childNode = own; parentNode = peer; }
            else if (p.AttachmentFix.TrySavedConnection("child", parent, child, out own, out peer))
            { childNode = peer; parentNode = own; }
            else if (!TryConnection(child, parent, out childNode, out parentNode))
            { FlightSkip(child, "stack connection unresolved"); return; }
            if ((child.srfAttachNode != null && child.srfAttachNode.attachedPart == parent) ||
                (childNode.attachedPart != parent && parentNode.attachedPart != child))
            { FlightSkip(child, "stack connection not confirmed"); return; }
            if (!p.FlightServoNodeReady(parentNode))
            { FlightSkip(child, "parent servo node not restored"); return; }
            Vector3 intendedGap;
            if (!c.AttachmentFix.FindSavedGap("parent", childNode.id, parentNode.id, child, out intendedGap) &&
                !p.AttachmentFix.FindSavedGap("child", parentNode.id, childNode.id, parent, out intendedGap))
            { FlightSkip(child, "no saved editor gap; resave craft in VAB"); return; }
            Vector3 actual = child.transform.TransformPoint(childNode.position);
            Vector3 expected = parent.transform.TransformPoint(parentNode.position) + intendedGap;
            Vector3 delta = expected - actual;
            if (!FiniteVector(delta)) { FlightSkip(child, "invalid gap"); return; }
            if (delta.sqrMagnitude < PositionEpsilon * PositionEpsilon)
            { ScaleDebug.Info(child, "robotics", "flight pre-joint placement already aligned"); return; }
            Part root = child.vessel.rootPart;
            var subtree = new HashSet<Part>();
            if (root == null || !CollectUnboundFlightSubtree(child, child.vessel, subtree))
            { FlightSkip(child, "subtree contains active physics, a servo, or an existing joint"); return; }
            // orgPos is a saved root-relative neutral position, not always
            // the current articulated world pose. Correct it only where it
            // agrees with the old live position. If already correct (or the
            // servo is posed away from neutral), never add the error twice.
            Vector3 originalDelta = root.transform.InverseTransformVector(delta);
            if (!FiniteVector(originalDelta)) { FlightSkip(child, "invalid root-space gap"); return; }
            var neutralPositions = new List<Part>();
            foreach (Part member in subtree)
                if ((root.transform.InverseTransformPoint(member.transform.position) - member.orgPos)
                    .sqrMagnitude < PositionEpsilon * PositionEpsilon)
                    neutralPositions.Add(member);
            MoveSubtree(child, delta, null, new HashSet<Part>());
            foreach (Part member in neutralPositions) member.orgPos += originalDelta;
            // KSP creates the joint immediately after this callback. Make
            // the corrected transform visible to PhysX before that happens.
            Physics.SyncTransforms();
            ScaleDebug.Info(child, "robotics", "flight pre-joint placement corrected; parent=" + parent.name +
                "; delta=" + ScaleDebug.Format(delta) + "; saved gap=" + ScaleDebug.Format(intendedGap) +
                "; neutral positions updated=" + neutralPositions.Count +
                "; residual=" + ScaleDebug.Format(child.transform.TransformPoint(childNode.position) - expected));
        }

        static bool FiniteVector(Vector3 v)
        {
            return !float.IsNaN(v.x) && !float.IsInfinity(v.x) &&
                !float.IsNaN(v.y) && !float.IsInfinity(v.y) &&
                !float.IsNaN(v.z) && !float.IsInfinity(v.z);
        }

        static void FlightSkip(Part child, string reason)
        {
            ScaleDebug.Info(child, "robotics", "flight pre-joint placement skipped: " + reason);
        }

        // All-or-nothing preflight. Never translate a detached servo body,
        // an already bound joint or launch clamp. An unbound dynamic body may
        // be placed during initial flight loading, before FlightGlobals.ready;
        // never move such a body on a running, unpacked vessel.
        static bool CollectUnboundFlightSubtree(Part member, Vessel vessel, HashSet<Part> found)
        {
            if (member == null || member.vessel != vessel || !found.Add(member) ||
                member.attachJoint != null || member.PermanentGroundContact) return false;
            ModulePartSculptor m = member.FindModuleImplementing<ModulePartSculptor>();
            if (m == null || m.IsStockServoPart) return false;
            foreach (Rigidbody body in member.GetComponentsInChildren<Rigidbody>(true))
                if (body != null && !body.isKinematic && !vessel.packed && !member.packed && FlightGlobals.ready)
                    return false;
            // A separate Unity joint may have been built by another module.
            if (member.GetComponentsInChildren<Joint>(true).Length != 0) return false;
            foreach (Part next in member.children)
                if (!CollectUnboundFlightSubtree(next, vessel, found)) return false;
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
            if (owner == null || peer == null) return false;
            foreach (KeyValuePair<string, Vector3> entry in savedGaps)
            {
                string[] ids = entry.Key.Split('\u001f');
                if (ids.Length != 3 || ids[0] != relation) continue;
                AttachNode own = FindStackNode(owner, ids[1]);
                AttachNode other = FindStackNode(peer, ids[2]);
                if (own == null || other == null ||
                    (own.attachedPart != null && own.attachedPart != peer) ||
                    (other.attachedPart != null && other.attachedPart != owner)) continue;
                if (ownNode != null) return false; // ambiguous saved records
                ownNode = own;
                peerNode = other;
            }
            return ownNode != null;
        }

        static AttachNode FindStackNode(Part owner, string id)
        {
            if (owner == null || string.IsNullOrEmpty(id)) return null;
            foreach (AttachNode node in owner.attachNodes)
                if (node != null && string.Equals(node.id, id, StringComparison.Ordinal))
                    return node;
            return null;
        }

        internal static void Schedule()
        {
            if (!HighLogic.LoadedSceneIsEditor) return;
            // A number of PartModules schedule the same newly loaded craft.
            // The latest schedule is used, but a completed recovery can never
            // be restarted by a normal editor scale or B9 subtype change.
            latestScheduleFrame = Time.frameCount;
            scheduledFrame = Time.frameCount + StartupDelayFrames;
            lastPartsCount = -1;
            stableSinceFrame = -1;
            lastPollFrame = -1;
            recoveryStarted = false;
            initialParts.Clear();
            observed.Clear();
        }

        internal static void Poll()
        {
            if (scheduledFrame < 0 || !HighLogic.LoadedSceneIsEditor ||
                Time.frameCount < scheduledFrame || lastPollFrame == Time.frameCount)
                return;
            lastPollFrame = Time.frameCount;
            // Do not fight a user's placement/offset operation during the
            // bounded startup retry window.
            if (recoveryStarted && (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1)))
            { StopRecovery(); return; }
            ShipConstruct ship = EditorLogic.fetch != null ? EditorLogic.fetch.ship : null;
            if (ship == null || ship.parts == null || ship.parts.Count == 0) return;
            if (ship.parts.Count != lastPartsCount)
            {
                // After recovery begins, a part-count change means the user is
                // editing the craft, not KSP finishing its initial load.
                if (recoveryStarted) { StopRecovery(); return; }
                lastPartsCount = ship.parts.Count;
                stableSinceFrame = Time.frameCount;
                return;
            }
            if (Time.frameCount - stableSinceFrame < 2) return;
            foreach (Part p in ship.parts)
            {
                ModulePartSculptor m = p != null ? p.FindModuleImplementing<ModulePartSculptor>() : null;
                if (m != null && !m.AttachmentReady &&
                    Time.frameCount - latestScheduleFrame < ReadyTimeoutFrames)
                    return;
            }
            try
            {
                if (!recoveryStarted)
                {
                    initialParts.Clear();
                    foreach (Part p in ship.parts)
                        if (p != null) initialParts.Add(p);
                    recoveryStarted = true;
                }
                HashSet<Part> visited = new HashSet<Part>();
                foreach (Part p in ship.parts)
                    if (p != null && p.parent == null)
                        RestoreSubtree(p, visited);
            }
            catch (Exception e)
            {
                Log.Error("Post-load attachment alignment failed: " + e);
                StopRecovery();
                return;
            }
            // Keep a bounded node-change watcher. It corrects B9's late
            // subtype/node writes but does not react to changes in part world
            // position from normal editor movement, and does not run later.
            if (Time.frameCount - latestScheduleFrame >= RecoveryWatchFrames)
                StopRecovery();
        }

        static void StopRecovery()
        {
            scheduledFrame = -1;
            recoveryStarted = false;
            initialParts.Clear();
            observed.Clear();
        }

        // KSP's node.attachedPart is the authority. Skipping surface attachments
        // avoids breaking off-axis radial placement or intentionally offset parts.
        internal static bool TryConnection(Part child, Part parent, out AttachNode source, out AttachNode destination)
        {
            source = null;
            destination = null;
            if (child == null || parent == null) return false;
            foreach (AttachNode node in child.attachNodes)
                if (node != null && node.attachedPart == parent && !string.IsNullOrEmpty(node.id))
                {
                    source = node;
                    break;
                }
            if (source == null)
            {
                // One-sided parent link: B9 may have recreated the child's
                // stack-node object without repopulating attachedPart yet.
                // Only accept an unambiguous opposite-facing child node.
                AttachNode linkedParent = null;
                foreach (AttachNode node in parent.attachNodes)
                    if (node != null && node.attachedPart == child)
                    {
                        if (linkedParent != null) return false;
                        linkedParent = node;
                    }
                if (linkedParent == null) return false;
                AttachNode match = null;
                foreach (AttachNode node in child.attachNodes)
                {
                    if (node == null || node.attachedPart != null ||
                        string.IsNullOrEmpty(node.id) ||
                        !OppositeNodeNormals(child, node, parent, linkedParent)) continue;
                    if (match != null) return false;
                    match = node;
                }
                if (match == null) return false;
                source = match;
                destination = linkedParent;
                return true;
            }
            float closest = float.MaxValue;
            Vector3 childWorld = child.transform.TransformPoint(source.position);
            foreach (AttachNode node in parent.attachNodes)
            {
                if (node == null || node.attachedPart != child || string.IsNullOrEmpty(node.id)) continue;
                float distance = (parent.transform.TransformPoint(node.position) - childWorld).sqrMagnitude;
                if (distance < closest)
                {
                    closest = distance;
                    destination = node;
                }
            }
            if (destination != null) return true;
            // One-sided child link: prefer a unique opposite-facing free
            // parent node. Never guess between multiple compatible nodes.
            AttachNode unlinked = null;
            foreach (AttachNode node in parent.attachNodes)
            {
                if (node == null || node.attachedPart != null ||
                    string.IsNullOrEmpty(node.id) ||
                    !OppositeNodeNormals(child, source, parent, node)) continue;
                if (unlinked != null) return false;
                unlinked = node;
            }
            destination = unlinked;
            return destination != null;
        }

        static bool OppositeNodeNormals(Part child, AttachNode childNode,
            Part parent, AttachNode parentNode)
        {
            Vector3 childNormal = child.transform.TransformDirection(childNode.orientation);
            Vector3 parentNormal = parent.transform.TransformDirection(parentNode.orientation);
            if (childNormal.sqrMagnitude < 1e-8f || parentNormal.sqrMagnitude < 1e-8f)
                return false;
            return Vector3.Dot(childNormal.normalized, parentNormal.normalized) < -0.8f;
        }

        static void RestoreSubtree(Part parent, HashSet<Part> visited)
        {
            if (parent == null || !visited.Add(parent)) return;
            foreach (Part child in parent.children)
            {
                if (child == null || !initialParts.Contains(child)) continue;
                RestoreConnection(child, parent);
                RestoreSubtree(child, visited); // top-down; child nodes are now final
            }
        }

        static void RestoreConnection(Part child, Part parent)
        {
            ModulePartSculptor childModule = child.FindModuleImplementing<ModulePartSculptor>();
            ModulePartSculptor parentModule = parent.FindModuleImplementing<ModulePartSculptor>();
            bool servoJoin = (childModule != null && childModule.NeedsStockServoRecovery) ||
                (parentModule != null && parentModule.NeedsStockServoRecovery);
            bool relevant = servoJoin || (childModule != null && childModule.HasStretchedGeometry) ||
                (parentModule != null && parentModule.HasStretchedGeometry);
            if (!relevant) return;
            AttachNode childNode, parentNode;
            if (!TryConnection(child, parent, out childNode, out parentNode))
            {
                // KSP/B9 can restore reciprocal AttachNode.attachedPart links
                // later than the parent tree. Prefer the persisted IDs over
                // guessing which node on a multi-node adapter is connected.
                AttachNode own, peer;
                if (childModule != null && childModule.AttachmentFix.TrySavedConnection(
                    "parent", child, parent, out own, out peer))
                { childNode = own; parentNode = peer; }
                else if (parentModule != null && parentModule.AttachmentFix.TrySavedConnection(
                    "child", parent, child, out own, out peer))
                { childNode = peer; parentNode = own; }
                else return;
            }

            // A preceding joint may have translated the rotor subtree.
            // Refresh the actual moving-node pose before measuring this join.
            if (servoJoin && !RefreshServoJoin(child, parent, childNode, parentNode)) return;
            ObservedJoin previous;
            bool wasObserved = observed.TryGetValue(child, out previous);
            // Stock servo startup can reposition a child without changing
            // local node coordinates. Recheck those joins during this bounded
            // load window; retain the ordinary node-change gate elsewhere.
            if (!servoJoin && wasObserved && previous.ChildNode == childNode &&
                previous.ParentNode == parentNode &&
                NodeGeometryHistory.Near(previous.ChildPosition, childNode.position) &&
                NodeGeometryHistory.Near(previous.ParentPosition, parentNode.position))
                return;
            observed[child] = new ObservedJoin {
                ChildNode = childNode, ParentNode = parentNode,
                ChildPosition = childNode.position, ParentPosition = parentNode.position
            };

            Vector3 intendedGap = Vector3.zero;
            bool saved = childModule != null && childModule.AttachmentFix.FindSavedGap(
                "parent", childNode.id, parentNode.id, child, out intendedGap);
            if (!saved)
                saved = parentModule != null && parentModule.AttachmentFix.FindSavedGap(
                    "child", parentNode.id, childNode.id, parent, out intendedGap);
            // Older 0.0.4.35 craft files have no gap record. Their stack nodes
            // were aligned during the edit, so zero is the safe legacy default.
            if (!saved) intendedGap = Vector3.zero;

            Vector3 actual = child.transform.TransformPoint(childNode.position);
            Vector3 expected = parent.transform.TransformPoint(parentNode.position) + intendedGap;
            Vector3 delta = new Vector3(
                (float)ScaleMath.AttachmentCorrection(expected.x, actual.x),
                (float)ScaleMath.AttachmentCorrection(expected.y, actual.y),
                (float)ScaleMath.AttachmentCorrection(expected.z, actual.z));
            if (delta.sqrMagnitude < PositionEpsilon * PositionEpsilon) return;
            Vector3 oldPosition = child.transform.position;
            MoveSubtree(child, delta, null, new HashSet<Part>());
            ScaleDebug.Change(child, "load attach", "stack position", oldPosition,
                child.transform.position, "parent=" + parent.name +
                "; child node=" + childNode.id + "; parent node=" + parentNode.id +
                "; saved offset=" + saved + "; servo chain=" + servoJoin);
        }

        // Some KSP constructs Unity-parent the connected parts, others do not.
        // Move the entire subassembly exactly once, without moving twice when
        // the parent's Transform already carries descendants along.
        static void MoveSubtree(Part part, Vector3 delta, Transform movedAncestor,
            HashSet<Part> visited)
        {
            if (part == null || !visited.Add(part)) return;
            if (movedAncestor == null || !part.transform.IsChildOf(movedAncestor))
            {
                part.transform.position += delta;
                movedAncestor = part.transform;
            }
            foreach (Part child in part.children)
                MoveSubtree(child, delta, movedAncestor, visited);
        }
    }
}
