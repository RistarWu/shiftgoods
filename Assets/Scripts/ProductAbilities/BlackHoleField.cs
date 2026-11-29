using UnityEngine;

namespace ShiftGoods
{
    public sealed class BlackHoleField : MonoBehaviour
    {
        private static readonly int EffectAge = Shader.PropertyToID("_EffectAge");

        [SerializeField, Min(0.1f)] private float radius = 3.2f;
        [SerializeField, Min(0.1f)] private float lifetime = 5f;
        [SerializeField, Min(0f)] private float pull = 13f;
        [SerializeField] private Renderer vortexVisual;

        private RollableProduct owner;
        private MaterialPropertyBlock visualProperties;
        private float spawnTime;

        private void Awake()
        {
            spawnTime = Time.time;
            if (vortexVisual != null)
            {
                visualProperties = new MaterialPropertyBlock();
                SetVisualAge(0f);
            }
            Destroy(gameObject, lifetime);
        }

        public void Initialize(RollableProduct source)
        {
            owner = source;
        }

        private void Update()
        {
            if (vortexVisual != null)
                SetVisualAge(Mathf.Clamp01((Time.time - spawnTime) / lifetime));
        }

        private void SetVisualAge(float age)
        {
            vortexVisual.GetPropertyBlock(visualProperties);
            visualProperties.SetFloat(EffectAge, age);
            vortexVisual.SetPropertyBlock(visualProperties);
        }

        private void FixedUpdate()
        {
            Vector3 center = transform.position;
            float rangeSquared = radius * radius;

            foreach (RollableProduct product in RollableProduct.ActiveProducts)
            {
                if (product == owner || product.IsCarried || !product.CanBecomeDynamic)
                    continue;

                Rigidbody body = product.Body;
                Vector3 offset = center - body.worldCenterOfMass;
                if (offset.sqrMagnitude > rangeSquared || !product.TryMakeDynamic())
                    continue;

                Vector3 attraction = Vector3.ClampMagnitude(offset * pull - body.linearVelocity * 4f, 42f);
                Vector3 support = body.useGravity ? -Physics.gravity : Vector3.zero;
                body.AddForce(attraction + support, ForceMode.Acceleration);
            }
        }
    }
}
