using UnityEngine;

namespace ShiftGoods
{
    [DisallowMultipleComponent]
    public sealed class CameraIntroMove : MonoBehaviour
    {
        [SerializeField] private Transform destination;
        [SerializeField, Min(0.1f)] private float duration = 6f;

        private Vector3 startPosition;
        private Quaternion startRotation;
        private float elapsed;

        private void Awake()
        {
            if (destination == null)
            {
                GameObject marker = GameObject.Find("Main Camera (1)");
                if (marker != null)
                    destination = marker.transform;
            }

            if (destination != null)
            {
                if (destination.TryGetComponent(out Camera camera))
                    camera.enabled = false;
                if (destination.TryGetComponent(out AudioListener listener))
                    listener.enabled = false;
            }

            startPosition = transform.position;
            startRotation = transform.rotation;
        }

        private void LateUpdate()
        {
            if (destination == null)
                return;

            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            transform.SetPositionAndRotation(
                Vector3.Lerp(startPosition, destination.position, t),
                Quaternion.Slerp(startRotation, destination.rotation, t));
        }
    }
}
