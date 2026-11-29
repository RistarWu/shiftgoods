using UnityEngine;

namespace ShiftGoods
{
    /// <summary>
    /// Per-level win score. Put this on the scene's <c>score</c> object and tune in the Inspector.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LevelScoreGoals : MonoBehaviour
    {
        [Tooltip("Win if score reaches this value when time ends.")]
        public int winScore = 20;

        public int RequiredScore => Mathf.Max(0, winScore);
    }
}
