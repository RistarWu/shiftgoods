using System;
using UnityEngine;

namespace ShiftGoods
{
    public sealed class CartAbility : ProductAbility
    {
        [SerializeField] private Transform loadPoint;
        [SerializeField] private Transform targetMarker;
        [SerializeField, Min(0.1f)] private float loadRange = 7f;
        [SerializeField, Min(0f)] private float driveSpeed = 3.6f;
        [SerializeField] private Vector2 basketHalfSize = new Vector2(0.83f, 0.93f);

        private RollableProduct loadTarget;
        private Collider[] basketOverlaps = new Collider[12];

        internal void SetLoadTarget(RollableProduct target) => loadTarget = target;

        internal bool CanLoad(RollableProduct target) => TryFindBasketOffset(target, out _);

        public override void Step(Vector3 movement, Ray aim, bool pressed, bool held)
        {
            DrivePlanar(movement, driveSpeed);
            TurnChassis(movement, 390f);

            if (pressed)
                Load(loadTarget);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!Product.IsControlled || (collision.rigidbody != null && !collision.rigidbody.isKinematic))
                return;

            // A hit can reach the shelf through goods that are still sitting on it.
            var shelf = collision.collider.GetComponentInParent<ToppleableShelf>();
            if (shelf != null)
                shelf.ReceiveCartImpact(collision);
        }

        public override void Preview(Ray aim)
        {
            if (targetMarker == null)
                return;

            targetMarker.gameObject.SetActive(loadTarget != null);
            if (loadTarget == null)
                return;

            Bounds bounds = loadTarget.GetSolidBounds();
            targetMarker.position = new Vector3(bounds.center.x, bounds.max.y + 0.22f, bounds.center.z);
        }

        public override void StopUsing()
        {
            loadTarget = null;
            if (targetMarker != null)
                targetMarker.gameObject.SetActive(false);
        }

        private bool IsInsideBasket(Rigidbody cargo, Bounds bounds)
        {
            Vector3 offset = loadPoint.InverseTransformPoint(cargo.worldCenterOfMass);
            float loadHeight = Mathf.Abs(loadPoint.lossyScale.y) * offset.y;
            return offset.y >= 0f && loadHeight <= bounds.size.y * 3f + 0.24f
                && Mathf.Abs(offset.x) <= basketHalfSize.x && Mathf.Abs(offset.z) <= basketHalfSize.y;
        }

        private bool TryFindBasketOffset(RollableProduct target, out Vector3 offset)
        {
            offset = default;
            if (loadPoint == null || target == null || target == Product
                || !target.isActiveAndEnabled || !target.CanBecomeDynamic || target.IsCarried || target.IsControlled
                || (target.Ability is SeaUrchinAbility urchin && urchin.HasCargo))
                return false;

            Bounds bounds = target.GetSolidBounds();
            if (bounds.extents.sqrMagnitude <= 0f || IsInsideBasket(target.Body, bounds)
                || bounds.SqrDistance(Product.Center) > loadRange * loadRange)
                return false;

            Bounds footprint = GetBasketSpaceBounds(target);
            if (footprint.extents.x > basketHalfSize.x || footprint.extents.z > basketHalfSize.y)
                return false;

            Vector3 across = loadPoint.TransformVector(new Vector3(footprint.center.x, 0f, footprint.center.z));
            Vector3 shift = -Horizontal(across);
            for (int shelf = 0; shelf < 3; shelf++)
            {
                float height = bounds.extents.y + 0.075f + shelf * (bounds.size.y + 0.08f);
                offset = shift + Vector3.up * (loadPoint.position.y + height - bounds.center.y);
                if (CanFit(target, bounds.center + offset, bounds.extents))
                    return true;
            }

            return false;
        }

        private Bounds GetBasketSpaceBounds(RollableProduct target)
        {
            Matrix4x4 worldToBasket = loadPoint.worldToLocalMatrix;
            var result = new Bounds();
            bool initialized = false;
            foreach (Collider shape in target.OwnColliders)
            {
                if (!shape.enabled || shape.isTrigger || shape.attachedRigidbody != target.Body)
                    continue;

                Bounds source = shape.bounds;
                Matrix4x4 toBasket = worldToBasket;
                if (shape is BoxCollider box)
                {
                    source = new Bounds(box.center, box.size);
                    toBasket *= box.transform.localToWorldMatrix;
                }
                else if (shape is MeshCollider mesh && mesh.sharedMesh != null)
                {
                    source = mesh.sharedMesh.bounds;
                    toBasket *= mesh.transform.localToWorldMatrix;
                }

                Vector3 extents = source.extents;
                Vector3 x = new Vector3(toBasket.m00, toBasket.m01, toBasket.m02);
                Vector3 y = new Vector3(toBasket.m10, toBasket.m11, toBasket.m12);
                Vector3 z = new Vector3(toBasket.m20, toBasket.m21, toBasket.m22);
                Vector3 half = shape is SphereCollider
                    ? new Vector3(x.magnitude, y.magnitude, z.magnitude) * extents.x
                    : new Vector3(ProjectHalfSize(extents, x), ProjectHalfSize(extents, y), ProjectHalfSize(extents, z));
                var projected = new Bounds(toBasket.MultiplyPoint3x4(source.center), half * 2f);
                if (initialized)
                    result.Encapsulate(projected);
                else
                {
                    result = projected;
                    initialized = true;
                }
            }

            return result;
        }

        private static float ProjectHalfSize(Vector3 extents, Vector3 direction) =>
            Mathf.Abs(direction.x) * extents.x + Mathf.Abs(direction.y) * extents.y + Mathf.Abs(direction.z) * extents.z;

        private void Load(RollableProduct target)
        {
            if (!TryFindBasketOffset(target, out Vector3 offset) || !target.TryMakeDynamic())
                return;

            Rigidbody cargo = target.Body;
            cargo.linearVelocity = Body.GetPointVelocity(cargo.worldCenterOfMass + offset);
            cargo.position += offset;
            cargo.angularVelocity = Vector3.zero;
        }

        private bool CanFit(RollableProduct target, Vector3 center, Vector3 extents)
        {
            int count = Physics.OverlapBoxNonAlloc(center, extents, basketOverlaps, Quaternion.identity, ~0,
                QueryTriggerInteraction.Ignore);
            while (count == basketOverlaps.Length)
            {
                Array.Resize(ref basketOverlaps, basketOverlaps.Length * 2);
                count = Physics.OverlapBoxNonAlloc(center, extents, basketOverlaps, Quaternion.identity, ~0,
                    QueryTriggerInteraction.Ignore);
            }

            for (int i = 0; i < count; i++)
            {
                Rigidbody owner = basketOverlaps[i].attachedRigidbody;
                if (owner != target.Body && owner != Body)
                    return false;
            }

            return true;
        }
    }
}
