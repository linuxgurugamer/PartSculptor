using System;
using System.Reflection;

using UnityEngine;

using static PartSculptor.RegisterToolbar;

namespace PartSculptor
{
    // Keep the stock aerodynamic law, actuator, PAW and actions. Each module
    // needs its own original frame and force application points, not the weld root.
    public sealed class ModuleWeldedControlSurface : ModuleControlSurface, ILiftProvider
    {
        [KSPField] public string weldFrameName = "";
        [KSPField] public string weldLiftPointName = "";
        [KSPField] public string weldPressurePointName = "";
        [KSPField] public float weldDeflectionDirection = 1f;
        private Transform frame, liftPoint, pressurePoint;
        private bool reportedMissing;
        private static readonly FieldInfo SourceBaseFrame = typeof(ModuleLiftingSurface).GetField("baseTransform",
            BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo SourceDeflectionDirection = typeof(ModuleControlSurface).GetField("deflectionDirection",
            BindingFlags.Instance | BindingFlags.NonPublic);

        internal static Transform OriginalFrame(ModuleControlSurface surface)
        {
            ModuleWeldedControlSurface welded = surface as ModuleWeldedControlSurface;
            if (welded != null)
            {
                return surface.part.FindModelTransform(welded.weldFrameName);
            }

            Transform original = SourceBaseFrame == null ? null : SourceBaseFrame.GetValue(surface) as Transform;
            return original ?? surface.part.transform;
        }
        internal static float OriginalDirection(ModuleControlSurface surface)
        {
            ModuleWeldedControlSurface welded = surface as ModuleWeldedControlSurface;
            return welded != null
                ? welded.weldDeflectionDirection
                : SourceDeflectionDirection == null ? 1f : (float)SourceDeflectionDirection.GetValue(surface);
        }

        private bool BindFrame()
        {
            if (part == null)
            {
                return false;
            }

            if (frame == null)
            {
                frame = part.FindModelTransform(weldFrameName);
            }

            if (liftPoint == null)
            {
                liftPoint = part.FindModelTransform(weldLiftPointName);
            }

            if (pressurePoint == null)
            {
                pressurePoint = part.FindModelTransform(weldPressurePointName);
            }

            if (frame == null || liftPoint == null || pressurePoint == null)
            {
                if (!reportedMissing)
                {
                    reportedMissing = true;
                    Log.Error("PartSculptor: [weld-control-surface] missing aerodynamic reference: " + weldFrameName);
                }
                return false;
            }
            baseTransform = frame;
            return true;
        }

        public override void OnStart(StartState state)
        {
            // Stock startup may recompute the symmetry fields from the single
            // welded part. Keep the values exported from this individual winglet.
            bool originalMirror = mirrorDeploy, originalUsesMirror = usesMirrorDeploy;
            bool originalPartInvert = partDeployInvert;
            base.OnStart(state);
            mirrorDeploy = originalMirror;
            usesMirrorDeploy = originalUsesMirror;
            partDeployInvert = originalPartInvert;
            if (BindFrame())
            {
                deflectionDirection = weldDeflectionDirection;
                Log.Info("PartSculptor: [weld-control-surface] bound " + transformName +
                    "; frame=" + weldFrameName + "; lift=" + weldLiftPointName + "; pressure=" + weldPressurePointName);
            }
        }

        protected override void FixedCtrlSurfaceUpdate(Vector3 vel)
        {
            if (!BindFrame())
            {
                return;
            }

            base.FixedCtrlSurfaceUpdate(vel);
        }

        protected override void CtrlSurfaceEditorUpdate(Vector3 CoM)
        {
            if (!BindFrame())
            {
                return;
            }

            base.CtrlSurfaceEditorUpdate(CoM);
        }

        // The stock module reads PART-level CoL/CoP while applying its forces.
        // Scope these synchronous calls to our original winglet's points; never
        // change the shared part transform, add a second force, or leave offsets
        // changed for another module. The markers also follow the exported model.
        private void UseSurfaceOffsets()
        {
            part.CoLOffset = part.transform.InverseTransformPoint(liftPoint.position);
            part.CoPOffset = part.transform.InverseTransformPoint(pressurePoint.position);
        }

        public new void FixedUpdate()
        {
            if (!BindFrame())
            {
                return;
            }

            Vector3 savedLift = part.CoLOffset, savedPressure = part.CoPOffset;
            try
            {
                UseSurfaceOffsets();
                base.FixedUpdate();
            }
            finally
            {
                part.CoLOffset = savedLift;
                part.CoPOffset = savedPressure;
            }
        }

        public new void OnCenterOfLiftQuery(CenterOfLiftQuery qry)
        {
            if (!BindFrame())
            {
                return;
            }

            Vector3 savedLift = part.CoLOffset, savedPressure = part.CoPOffset;
            try
            {
                UseSurfaceOffsets();
                base.OnCenterOfLiftQuery(qry);
            }
            finally
            {
                part.CoLOffset = savedLift;
                part.CoPOffset = savedPressure;
            }
        }
    }
}
