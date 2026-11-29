using UnityEngine;

namespace ShiftGoods
{
    [DisallowMultipleComponent]
    public sealed class GhostIntroTarget : MonoBehaviour
    {
        [SerializeField, Min(0.01f)] private float speed = 2.5f;
        [SerializeField, Min(0f)] private float startDelay = 2f;

        public float Speed => speed;
        public float StartDelay => startDelay;
    }
}
