using UnityEngine;

namespace EcoWash
{
    /// <summary>
    /// Trigger volume around a scaffold ladder. The FirstPersonController looks for these
    /// and switches into climbing mode while the player pushes toward the ladder.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class Ladder : MonoBehaviour
    {
        [Tooltip("Horizontal direction from the ladder toward the climber.")]
        public Vector3 toClimber = Vector3.forward;
        [Tooltip("Horizontal direction to step off at the top.")]
        public Vector3 exitDir = Vector3.forward;
        public float bottomY;
        public float topY;
        [Tooltip("World-space point on the ladder's climbing line (x/z used).")]
        public Vector3 linePoint;
    }
}
