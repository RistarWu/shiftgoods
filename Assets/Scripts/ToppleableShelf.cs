using UnityEngine;

namespace ShiftGoods
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshCollider))]
    public sealed class ToppleableShelf : MonoBehaviour
    {
        private static readonly float[] TipAngles = { 0f, 45f, -45f, 90f, -90f, 135f, -135f, 180f };

        [SerializeField, Min(0.1f)] private float minimumImpactSpeed = 1.6f;
        [SerializeField, Range(0.12f, 0.88f)] private float backPanelDepth = 0.5f;
        [SerializeField] private Transform[] productRows = System.Array.Empty<Transform>();

        private MeshCollider displayCollider;
        private Rigidbody body;
        private Vector3 tipAxis;
        private float impactTimeLeft;

        private void Awake()
        {
            displayCollider = GetComponent<MeshCollider>();
            if (TryGetComponent<BoxCollider>(out _))
                return;

            Bounds shape = displayCollider.sharedMesh.bounds;
            var foot = gameObject.AddComponent<BoxCollider>();
            foot.size = new Vector3(shape.size.x * 0.98f, shape.size.y * 0.13f, shape.size.z * 0.98f);
            foot.center = new Vector3(shape.center.x, shape.min.y + foot.size.y * 0.5f, shape.center.z);
        }

        internal void ReceiveCartImpact(Collision collision)
        {
            if (body != null)
                return;

            Vector3 velocity = Vector3.ProjectOnPlane(collision.relativeVelocity, Vector3.up);
            if (velocity.sqrMagnitude < minimumImpactSpeed * minimumImpactSpeed)
                return;

            for (int i = 0; i < collision.contactCount; i++)
            {
                var contact = collision.GetContact(i);
                Vector3 direction = Vector3.ProjectOnPlane(-contact.normal, Vector3.up).normalized;
                if (Mathf.Abs(Vector3.Dot(velocity, direction)) < minimumImpactSpeed)
                    continue;

                if (displayCollider.bounds.SqrDistance(contact.point) > 0.15f * 0.15f)
                    continue;

                Vector3 impactDirection = Vector3.Dot(velocity, direction) >= 0f ? velocity : -velocity;
                Topple(impactDirection.normalized);
                return;
            }
        }

        private void FixedUpdate()
        {
            if (impactTimeLeft <= 0f)
                return;

            impactTimeLeft -= Time.fixedDeltaTime;
            // The cart keeps loading the base briefly while the weight shifts past the edge.
            if (Vector3.Dot(body.rotation * Vector3.up, Vector3.up) > 0.58f)
                body.AddTorque(tipAxis * 42f, ForceMode.Acceleration);
            else
                impactTimeLeft = 0f;
        }

        private void Topple(Vector3 direction)
        {
            Bounds shape = displayCollider.sharedMesh.bounds;
            direction = FindClearDirection(shape, direction);
            ReleaseProducts(direction);

            // The detailed display mesh can stay concave until it has to move.
            displayCollider.enabled = false;

            var panel = gameObject.AddComponent<BoxCollider>();
            panel.size = new Vector3(shape.size.x * 0.97f, shape.size.y * 0.98f, shape.size.z * 0.22f);
            panel.center = new Vector3(shape.center.x, shape.center.y,
                Mathf.Lerp(shape.min.z, shape.max.z, backPanelDepth));

            body = gameObject.AddComponent<Rigidbody>();
            body.mass = 12f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            // As the shelf starts rotating around its far foot, its center also rises.
            float halfSpan = Mathf.Abs(Vector3.Dot(direction, transform.TransformVector(Vector3.right * shape.extents.x)))
                + Mathf.Abs(Vector3.Dot(direction, transform.TransformVector(Vector3.forward * shape.extents.z)));
            float spin = Mathf.Min(4.2f, 3.2f / Mathf.Max(0.1f, halfSpan));
            tipAxis = Vector3.Cross(Vector3.up, direction);
            body.linearVelocity = direction * 1.2f + Vector3.up * (halfSpan * spin);
            body.angularVelocity = tipAxis * spin;
            impactTimeLeft = 0.32f;
        }

        private Vector3 FindClearDirection(Bounds shape, Vector3 impactDirection)
        {
            Vector3 extents = Vector3.Scale(shape.extents, Abs(transform.lossyScale));
            Vector3 center = transform.TransformPoint(shape.center + Vector3.up * (shape.extents.y * 0.42f));
            var probe = new Vector3(extents.x * 0.88f, extents.y * 0.2f, extents.z * 0.42f);
            float reach = extents.y * 1.65f;
            float bestScore = float.NegativeInfinity;
            Vector3 bestDirection = impactDirection;

            // In a tight aisle, favor the side that has room for the upper half of the shelf.
            foreach (float angle in TipAngles)
            {
                Vector3 direction = Quaternion.AngleAxis(angle, Vector3.up) * impactDirection;
                float clearance = reach;
                foreach (RaycastHit hit in Physics.BoxCastAll(center, probe, direction, transform.rotation, reach,
                             ~0, QueryTriggerInteraction.Ignore))
                {
                    if (hit.collider.transform.IsChildOf(transform)
                        || (hit.rigidbody != null && !hit.rigidbody.isKinematic)
                        || hit.collider.bounds.size.y < 0.55f)
                        continue;

                    clearance = Mathf.Min(clearance, hit.distance);
                }

                float score = clearance - Mathf.Abs(angle) / 180f * 0.28f;
                if (score <= bestScore)
                    continue;

                bestScore = score;
                bestDirection = direction;
                if (angle == 0f && clearance >= reach)
                    break;
            }

            return bestDirection;
        }

        private void ReleaseProducts(Vector3 direction)
        {
            foreach (Transform row in productRows)
            {
                if (row == null)
                    continue;

                for (int i = row.childCount - 1; i >= 0; i--)
                {
                    Transform item = row.GetChild(i);
                    if (!item.gameObject.activeInHierarchy)
                        continue;

                    item.SetParent(null, true);
                    var product = item.GetComponentInChildren<RollableProduct>();
                    if (product != null)
                    {
                        if (product.Body.isKinematic && product.TryMakeDynamic())
                            product.Body.linearVelocity = direction * 0.45f;
                        continue;
                    }

                    DropDisplayItem(item, direction);
                }
            }
        }

        private static void DropDisplayItem(Transform item, Vector3 direction)
        {
            var itemBody = item.GetComponentInChildren<Rigidbody>();
            if (itemBody != null && !itemBody.isKinematic)
                return;

            bool hasSolidCollider = false;
            foreach (Collider collider in item.GetComponentsInChildren<Collider>())
            {
                if (!collider.enabled || collider.isTrigger
                    || (itemBody != null && collider.attachedRigidbody != itemBody))
                    continue;

                if (collider is MeshCollider mesh && !mesh.convex)
                    mesh.enabled = false;
                else
                    hasSolidCollider = true;
            }

            if (!hasSolidCollider)
            {
                var visual = item.GetComponentInChildren<MeshRenderer>();
                if (visual == null)
                    return;

                Transform shape = itemBody != null ? itemBody.transform : visual.transform;
                Bounds bounds = visual.localBounds;
                var box = shape.gameObject.AddComponent<BoxCollider>();
                box.center = shape.InverseTransformPoint(visual.transform.TransformPoint(bounds.center));
                Matrix4x4 toShape = shape.worldToLocalMatrix * visual.localToWorldMatrix;
                Vector3 size = bounds.size;
                box.size = (Abs(toShape.MultiplyVector(Vector3.right * size.x))
                    + Abs(toShape.MultiplyVector(Vector3.up * size.y))
                    + Abs(toShape.MultiplyVector(Vector3.forward * size.z))) * 0.9f;
            }

            itemBody ??= item.gameObject.AddComponent<Rigidbody>();
            itemBody.isKinematic = false;
            itemBody.useGravity = true;
            itemBody.mass = 0.25f;
            itemBody.linearDamping = 0.2f;
            itemBody.linearVelocity = direction * 0.45f;
        }

        private static Vector3 Abs(Vector3 value) =>
            new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
    }
}
