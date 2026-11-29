using UnityEngine;

namespace ShiftGoods
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class PosterWallTrack : MonoBehaviour
    {
        internal const float SurfaceGap = 0.045f;
        private const float ProbeInset = 0.04f;
        private const float WallFloorSeam = 0.24f;
        private static readonly RaycastHit[] SurfaceHits = new RaycastHit[12];

        [SerializeField, Min(0.035f)] private float clearance = 0.105f;

        internal static bool TrySlide(Pose current, Vector3 movement, Vector3 viewDirection, float step, out Pose pose)
        {
            pose = current;
            Vector3 normal = current.rotation * Vector3.forward;
            Vector3 cameraForward = Vector3.ProjectOnPlane(viewDirection, Vector3.up).normalized;
            Vector3 rightOfCamera = Vector3.Cross(Vector3.up, cameraForward);
            Vector3 slide = movement;
            if (normal.y < 0.7f)
            {
                Vector3 rightOfPoster = Vector3.Cross(normal, Vector3.up).normalized;
                Vector3 up = Vector3.Cross(rightOfPoster, normal);
                slide = rightOfPoster * Vector3.Dot(movement, rightOfCamera) + up * Vector3.Dot(movement, cameraForward);
            }

            slide = Vector3.ProjectOnPlane(slide, normal);
            if (slide.sqrMagnitude < 0.0001f)
                return false;

            float travel = step * Mathf.Clamp01(slide.magnitude);
            Vector3 direction = slide.normalized;
            Vector3 next = current.position + direction * travel;

            // A surface in the way forms an inside corner, including the wall-floor seam.
            if (FindSurface(current.position, direction, travel + SurfaceGap, -direction, 0.5f, out RaycastHit surface) ||
                (normal.y > 0.7f && FindSurface(current.position + Vector3.up * WallFloorSeam,
                    direction, travel + SurfaceGap, -direction, 0.5f, out surface)) ||
                FindSurface(next + normal * SurfaceGap, -normal, 0.26f, normal, 0.7f, out surface))
            {
                pose = OnSurface(surface, current.rotation, normal);
                return true;
            }

            // At an outside corner the old surface disappears. Probe back around its edge.
            Vector3 around = next - normal * (SurfaceGap + ProbeInset);
            if (!FindSurface(around, -direction, travel + SurfaceGap * 2f, direction, 0.55f, out surface) &&
                !(direction.y < -0.45f && FindSurface(current.position, direction, travel + WallFloorSeam,
                    Vector3.up, 0.7f, out surface)))
                return false;

            pose = OnSurface(surface, current.rotation, normal);
            return true;
        }

        private static Pose OnSurface(RaycastHit hit, Quaternion previous, Vector3 previousNormal)
        {
            Vector3 top = hit.normal.y < 0.7f ? Vector3.up : previous * Vector3.up;
            top = Vector3.ProjectOnPlane(top, hit.normal);
            if (top.sqrMagnitude < 0.01f)
                top = Vector3.ProjectOnPlane(-previousNormal, hit.normal);
            return new Pose(hit.point + hit.normal * SurfaceGap, Quaternion.LookRotation(hit.normal, top));
        }

        private static bool FindSurface(Vector3 origin, Vector3 direction, float range, Vector3 expectedNormal,
            float alignment, out RaycastHit surface)
        {
            int count = Physics.RaycastNonAlloc(origin, direction, SurfaceHits, range, ~0, QueryTriggerInteraction.Ignore);
            var hits = count == SurfaceHits.Length
                ? Physics.RaycastAll(origin, direction, range, ~0, QueryTriggerInteraction.Ignore)
                : SurfaceHits;
            if (hits != SurfaceHits)
                count = hits.Length;

            surface = default;
            float nearestDistance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.rigidbody != null || hit.collider is CharacterController || hit.normal.y < -0.35f ||
                    hit.distance >= nearestDistance || Vector3.Dot(hit.normal, expectedNormal) < alignment)
                    continue;
                surface = hit;
                nearestDistance = hit.distance;
            }

            return surface.collider != null;
        }

        public Pose Evaluate(ref float distance, float heightAboveBottom)
        {
            var wall = GetComponent<BoxCollider>();
            Vector3 half = wall.size * 0.5f + new Vector3(clearance, 0f, clearance);
            float width = half.x * 2f;
            float depth = half.z * 2f;
            distance = Mathf.Repeat(distance, (width + depth) * 2f);

            float height = heightAboveBottom - half.y;
            float remaining = distance;
            Vector3 point;
            Vector3 outward;
            if (remaining < width)
            {
                point = new Vector3(-half.x + remaining, height, half.z);
                outward = Vector3.forward;
            }
            else if (remaining < width + depth)
            {
                remaining -= width;
                point = new Vector3(half.x, height, half.z - remaining);
                outward = Vector3.right;
            }
            else if (remaining < width * 2f + depth)
            {
                remaining -= width + depth;
                point = new Vector3(half.x - remaining, height, -half.z);
                outward = Vector3.back;
            }
            else
            {
                remaining -= width * 2f + depth;
                point = new Vector3(-half.x, height, -half.z + remaining);
                outward = Vector3.left;
            }

            return new Pose(transform.TransformPoint(point + wall.center),
                Quaternion.LookRotation(transform.TransformDirection(outward), transform.up));
        }
    }
}
