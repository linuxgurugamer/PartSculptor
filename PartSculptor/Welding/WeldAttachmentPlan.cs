using UnityEngine;

namespace PartSculptor
{
    internal sealed class WeldAttachmentPlan
    {
        internal WeldPartPlan Owner
        {
            get; set;
        }
        internal bool Surface, DuplicateId, ExternallyAttached;
        internal string Reason;
        internal string ConfigKey => Surface ? "node_attach" : "node_stack_" + OutputId;
        internal string OriginalId
        {
            get; set;
        }
        internal string OutputId
        {
            get; set;
        }
        internal Vector3 Position
        {
            get; set;
        }
        internal Vector3 Orientation
        {
            get; set;
        }
        internal int Size
        {
            get; set;
        }
        internal bool InternalConnection
        {
            get; set;
        }
        internal bool Include
        {
            get; set;
        }
    }
}
