using UnityEngine;

namespace ShiftGoods
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)]
    public sealed class ShopStock : MonoBehaviour
    {
        [SerializeField] private Transform[] merchandise = System.Array.Empty<Transform>();
        [SerializeField] private Transform[] waterBottles = System.Array.Empty<Transform>();
        [SerializeField] private DrinkDrop drinkDropPrefab;

        private void Awake()
        {
            foreach (Transform item in merchandise)
                InstallProduct(item, false);
            foreach (Transform item in waterBottles)
                InstallProduct(item, true);
        }

        private void InstallProduct(Transform item, bool isWaterBottle)
        {
            if (item == null)
                return;

            var product = item.GetComponentInChildren<RollableProduct>(true);
            if (product != null && (!isWaterBottle || product.TryGetComponent<DrinkAbility>(out _)))
                return;

            var body = item.GetComponentInChildren<Rigidbody>(true);
            Transform root = body != null ? body.transform : item;
            if (!GetVisualBounds(root, out Bounds bounds))
                return;

            if (product == null)
            {
                PrepareColliders(root, bounds);
                body ??= root.gameObject.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = true;
                body.constraints = RigidbodyConstraints.None;
                body.linearDamping = 0.18f;
                body.angularDamping = 0.55f;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                product = root.gameObject.AddComponent<RollableProduct>();
            }

            if (isWaterBottle && drinkDropPrefab != null)
            {
                var mouth = new GameObject("Bottle Mouth").transform;
                mouth.SetParent(root, false);
                mouth.localPosition = new Vector3(bounds.center.x, bounds.max.y + 0.025f /
                    Mathf.Max(0.001f, Mathf.Abs(root.lossyScale.y)), bounds.center.z);
                mouth.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                root.gameObject.AddComponent<DrinkAbility>().ConfigureBottle(drinkDropPrefab, mouth);
            }

            product.ConfigureStock(isWaterBottle ? 20 : 10);
        }

        private static void PrepareColliders(Transform root, Bounds bounds)
        {
            bool hasShape = false;
            foreach (Collider candidate in root.GetComponentsInChildren<Collider>(true))
            {
                if (!candidate.enabled || candidate.isTrigger)
                    continue;

                if (candidate is MeshCollider mesh && (!mesh.convex || mesh.sharedMesh == null))
                    mesh.enabled = false;
                else
                    hasShape = true;
            }

            if (hasShape)
                return;

            var collider = root.gameObject.AddComponent<BoxCollider>();
            collider.center = bounds.center;
            Vector3 scale = Abs(root.lossyScale);
            Vector3 size = bounds.size * 0.88f;
            collider.size = new Vector3(
                Mathf.Max(size.x, 0.003f / Mathf.Max(scale.x, 0.001f)),
                Mathf.Max(size.y, 0.003f / Mathf.Max(scale.y, 0.001f)),
                Mathf.Max(size.z, 0.003f / Mathf.Max(scale.z, 0.001f)));
        }

        private static bool GetVisualBounds(Transform root, out Bounds bounds)
        {
            bounds = default;
            bool hasBounds = false;
            foreach (MeshRenderer mesh in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!mesh.enabled)
                    continue;

                Matrix4x4 toRoot = root.worldToLocalMatrix * mesh.localToWorldMatrix;
                Bounds visual = mesh.localBounds;
                Vector3 size = Abs(toRoot.MultiplyVector(Vector3.right * visual.size.x))
                    + Abs(toRoot.MultiplyVector(Vector3.up * visual.size.y))
                    + Abs(toRoot.MultiplyVector(Vector3.forward * visual.size.z));
                var part = new Bounds(toRoot.MultiplyPoint3x4(visual.center), size);
                if (hasBounds)
                    bounds.Encapsulate(part);
                else
                    bounds = part;
                hasBounds = true;
            }
            return hasBounds;
        }

        private static Vector3 Abs(Vector3 value) =>
            new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
    }
}
